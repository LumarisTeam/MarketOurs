// Contract tests for full-plan finding 01 (comment uploads). Pure Node: no browser, no network,
// no .env. The real sources are compiled in memory and run against in-process stubs.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const read = (path) => readFileSync(join(root, path), 'utf8');
const detail = read('src/pages/post/detail.tsx');
const detailAst = ts.createSourceFile('detail.tsx', detail, ts.ScriptTarget.ES2023, true, ts.ScriptKind.TSX);

const compile = (source) =>
  ts.transpileModule(source, {
    compilerOptions: { target: ts.ScriptTarget.ES2023, module: ts.ModuleKind.CommonJS },
  }).outputText;

function visit(node, callback) {
  callback(node);
  ts.forEachChild(node, (child) => visit(child, callback));
}

/** Compiles the real upload helper out of the page and binds it to stubs. */
function uploadHelper(fileService, compressImages) {
  let source;
  visit(detailAst, (node) => {
    if (ts.isFunctionDeclaration(node) && node.name?.text === 'uploadCommentImageFiles') source = node.getText();
  });
  assert.ok(source, 'uploadCommentImageFiles must exist');
  return new Function('fileService', 'compressImages', `${compile(source)}; return uploadCommentImageFiles;`)(
    fileService,
    compressImages,
  );
}

test('FullPlanFinding01 upload helper returns the key the files were uploaded with', async () => {
  const uploads = [];
  const upload = uploadHelper(
    {
      getUploadKey: async () => ({ data: { key: 'synthetic-key', expiresIn: 1800 } }),
      uploadStream: async (files, key) => {
        uploads.push({ files, key });
        return { data: ['/uploads/images/a.webp'] };
      },
    },
    async (files) => files,
  );
  assert.deepEqual(await upload([{ name: 'a.png' }]), {
    images: ['/uploads/images/a.webp'],
    uploadKey: 'synthetic-key',
  });
  assert.deepEqual(uploads.map((u) => u.key), ['synthetic-key']);
});

test('FullPlanFinding01 no files means no key request and no uploadKey', async () => {
  const fail = async () => assert.fail('must not be called');
  const upload = uploadHelper({ getUploadKey: fail, uploadStream: fail }, fail);
  const result = await upload([]);
  assert.deepEqual(result.images, []);
  assert.equal(result.uploadKey, undefined);
});

test('FullPlanFinding01 every comment create/update call on the page forwards uploadKey', () => {
  const calls = [];
  visit(detailAst, (node) => {
    if (!ts.isCallExpression(node) || !ts.isPropertyAccessExpression(node.expression)) return;
    if (node.expression.expression.getText() !== 'commentService') return;
    if (!['createComment', 'updateComment', 'replyComment'].includes(node.expression.name.text)) return;
    const body = node.arguments.at(-1);
    assert.ok(ts.isObjectLiteralExpression(body));
    calls.push(body.properties.map((p) => p.name?.getText()));
  });
  assert.equal(calls.length, 3);
  for (const names of calls) assert.ok(names.includes('uploadKey'), `missing uploadKey in {${names}}`);
});

test('FullPlanFinding01 comment DTO types accept the optional uploadKey', () => {
  const probe = join(root, 'src/types/__probe.ts');
  const text = `import type { CommentCreateDto, CommentUpdateDto } from './models';
export const a: CommentCreateDto = { content: '', userId: '', postId: '', uploadKey: 'k' };
export const b: CommentCreateDto = { content: '', userId: '', postId: '' };
export const c: CommentUpdateDto = { content: '', uploadKey: 'k' };
export const d: CommentUpdateDto = { content: '' };`;
  const options = { strict: true, noEmit: true, skipLibCheck: true, types: [], module: ts.ModuleKind.ESNext,
    moduleResolution: ts.ModuleResolutionKind.Bundler, target: ts.ScriptTarget.ES2023 };
  const host = ts.createCompilerHost(options);
  const { getSourceFile, fileExists } = host;
  host.getSourceFile = (name, ...rest) =>
    name === probe ? ts.createSourceFile(name, text, ts.ScriptTarget.ES2023) : getSourceFile.call(host, name, ...rest);
  host.fileExists = (name) => name === probe || fileExists.call(host, name);
  const program = ts.createProgram([probe], options, host);
  const errors = program
    .getSemanticDiagnostics(program.getSourceFile(probe))
    .map((d) => ts.flattenDiagnosticMessageText(d.messageText, ' '));
  assert.deepEqual(errors, []);
});

test('FullPlanFinding01 commentService sends uploadKey unchanged for create, reply and update', async () => {
  const sent = [];
  const record = (method) => async (path, data) => sent.push([method, path, data]);
  const module = { exports: {} };
  new Function('require', 'module', 'exports', compile(read('src/services/commentService.ts')))(
    () => ({ apiClient: { post: record('POST'), put: record('PUT') } }),
    module,
    module.exports,
  );
  const { commentService } = module.exports;
  const body = { content: 'x', images: ['/uploads/images/a.webp'], userId: 'u', postId: 'p', uploadKey: 'k' };
  await commentService.createComment(body);
  await commentService.replyComment('c', body);
  await commentService.updateComment('c', { content: 'x', uploadKey: 'k' });
  assert.deepEqual(
    sent.map(([method, path, data]) => [method, path, data.uploadKey]),
    [['POST', '/Comment', 'k'], ['POST', '/Comment/c/reply', 'k'], ['PUT', '/Comment/c', 'k']],
  );
});
