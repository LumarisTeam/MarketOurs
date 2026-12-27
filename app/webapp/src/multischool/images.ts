export type ImageTarget =
  | { kind: "direct"; url: string }
  | { kind: "private"; path: string }
  | { kind: "blocked" };

const PRIVATE = /^\/v2\/s\/([a-z0-9-]+)\/File\/[A-Za-z0-9-]+$/;

/**
 * 图片地址有三种：私有附件、旧的 /uploads/ 相对地址、绝对地址。
 * 私有附件只能由所属学校的页面携带该校令牌读取，从不作为 img 地址直接使用。
 */
export function classifyImage(src: string | null | undefined, slug: string | null, baseUrl: string): ImageTarget {
  if (!src) return { kind: "blocked" };
  const value = src.startsWith(`${baseUrl}/v2/`) ? src.slice(baseUrl.length) : src;
  const [path, query] = value.split("?");
  if (path.startsWith("/v2/")) {
    const match = PRIVATE.exec(path);
    if (!match || match[1] !== slug) return { kind: "blocked" };
    return { kind: "private", path: query === "variant=thumbnail" ? value : path };
  }
  if (value.startsWith("/uploads/")) return { kind: "direct", url: baseUrl + value };
  // 页面的默认头像会以成员 ID 请求第三方；改为显示姓名缩写，不向外发送成员标识。
  if (/^https:\/\/api\.dicebear\.com\/.*[?&]seed=[^&]{16,}/.test(value)) return { kind: "blocked" };
  if (/^(https?:|blob:|data:image\/)/.test(value) || (value.startsWith("/") && !value.startsWith("//"))) return { kind: "direct", url: value };
  return { kind: "blocked" };
}

interface Entry {
  users: number;
  url: string | null;
  load: Promise<string>;
}

/** 私有图片只存在于内存中的 Blob；最后一个使用者离开、登出或换号时立即释放。 */
export class PrivateImages {
  private entries = new Map<string, Entry>();
  private readonly fetchBlob: (path: string) => Promise<Blob>;
  private readonly create: (blob: Blob) => string;
  private readonly revoke: (url: string) => void;

  constructor(fetchBlob: (path: string) => Promise<Blob>, create = (blob: Blob) => URL.createObjectURL(blob), revoke = (url: string) => URL.revokeObjectURL(url)) {
    this.fetchBlob = fetchBlob;
    this.create = create;
    this.revoke = revoke;
  }

  get size() {
    return this.entries.size;
  }

  acquire(path: string): { url: Promise<string>; release: () => void } {
    let entry = this.entries.get(path);
    if (!entry) {
      const created: Entry = { users: 0, url: null, load: Promise.resolve("") };
      created.load = this.fetchBlob(path).then((blob) => {
        const url = this.create(blob);
        if (this.entries.get(path) !== created) {
          this.revoke(url);
          throw new Error("released");
        }
        created.url = url;
        return url;
      }).catch((error: unknown) => {
        if (this.entries.get(path) === created) this.entries.delete(path);
        throw error;
      });
      this.entries.set(path, created);
      entry = created;
    }
    const held = entry;
    held.users++;
    let released = false;
    return {
      url: held.load,
      release: () => {
        if (released) return;
        released = true;
        if (--held.users > 0 || this.entries.get(path) !== held) return;
        this.drop(path, held);
      },
    };
  }

  clear() {
    for (const [path, entry] of [...this.entries]) this.drop(path, entry);
  }

  private drop(path: string, entry: Entry) {
    this.entries.delete(path);
    if (entry.url) this.revoke(entry.url);
  }
}
