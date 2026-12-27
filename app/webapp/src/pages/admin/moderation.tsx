import { useState } from "react"
import { Link } from "react-router"
import { adminService } from "../../services/adminService"
import type { PagedResult, PostTagDto } from "../../types"
import { formatLocalDateTime } from "../../lib/dateTime"
import { useLoad } from "../../hooks/useLoad"
import { ActionDialog, Badge, Empty, ErrorNote, Loading, Pager, SelectField } from "../../components/school/kit"
import { Input } from "../../components/ui/input"
import { OptimizedImage } from "../../components/ui/optimized-image"

export type ModerationKind = "Post" | "Comment" | "TeacherComment"
interface Item {
  id: string; title: string; text: string; author: string; images: string[]; createdAt: string; isReview: boolean; reason?: string | null;
  link?: string; tagId?: string | null;
}
const PAGE_SIZE = 10
const names: Record<ModerationKind, string> = { Post: "帖子", Comment: "评论", TeacherComment: "教师评价" }

async function load(kind: ModerationKind, page: number, pending: boolean, keyword: string): Promise<{ data: PagedResult<Item> }> {
  const convert = <T,>(result: { data: PagedResult<T> }, map: (item: T) => Item) => ({ data: { ...result.data, items: result.data.items.map(map) } })
  if (kind === "Post") return convert(await adminService.getPosts(page, PAGE_SIZE, pending, keyword), (p) => ({
    id: p.id, title: p.title, text: p.content, author: p.author?.name ?? "", images: p.images, createdAt: p.createdAt, isReview: p.isReview, reason: p.aiReason, link: `/post/${p.id}`, tagId: p.tagId,
  }))
  if (kind === "Comment") return convert(await adminService.getPendingComments(page, PAGE_SIZE), (c) => ({
    id: c.id, title: "", text: c.content, author: c.author?.name ?? "", images: c.images, createdAt: c.createdAt, isReview: c.isReview, reason: c.aiReason, link: `/post/${c.postId}`,
  }))
  return convert(await adminService.getPendingTeacherComments(page, PAGE_SIZE), (r) => ({
    id: r.key, title: `${r.teacherName} · ${r.courseName} · ${r.star} 星`, text: r.comment ?? "", author: r.author?.name ?? "", images: [], createdAt: r.createdOn, isReview: r.isReview, reason: r.aiReason,
  }))
}

export function ModerationPage({ kind }: { kind: ModerationKind }) {
  const [page, setPage] = useState(1)
  const [pending, setPending] = useState(true)
  const [keyword, setKeyword] = useState("")
  const { data, error, loading, reload } = useLoad(`${kind}:${pending}:${keyword}:${page}`, () => load(kind, page, pending, keyword.trim()))
  const tags = useLoad(kind === "Post" ? "tags" : null, adminService.getPostTags)
  const act = async (action: Promise<unknown>) => {
    await action
    if (data?.items.length === 1 && page > 1) setPage(page - 1)
    else reload()
  }

  return (
    <div className="space-y-6">
      <header className="flex flex-wrap items-end justify-between gap-3">
        <h1 className="text-3xl font-bold tracking-tight">{names[kind]}审核</h1>
        {kind === "Post" && (
          <div className="flex items-end gap-3">
            {!pending && <Input aria-label="搜索帖子" placeholder="搜索帖子" value={keyword} maxLength={64} onChange={(e) => { setKeyword(e.target.value); setPage(1) }} className="h-11 rounded-2xl" />}
            <SelectField label="范围" value={pending ? "pending" : "approved"} onChange={(value) => { setPending(value === "pending"); setKeyword(""); setPage(1) }} options={[["pending", "待审"], ["approved", "已通过"]]} />
          </div>
        )}
      </header>
      <ErrorNote error={error} onRetry={reload} />
      {loading && <Loading />}
      {data?.items.length === 0 && <Empty>没有需要处理的{names[kind]}</Empty>}
      <ul className="space-y-4">
        {data?.items.map((item) => (
          <li key={item.id} data-item={item.id} className="space-y-3 rounded-3xl border border-border/50 bg-card p-5">
            <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
              <Badge tone={item.isReview ? "good" : "warn"}>{item.isReview ? "已通过" : "待审"}</Badge>
              <span>{item.author}</span><span>{formatLocalDateTime(item.createdAt)}</span>
              {item.link && <Link to={item.link} className="text-primary hover:underline">查看原文</Link>}
            </div>
            {item.title && <p className="font-semibold">{item.title}</p>}
            <p className="whitespace-pre-wrap break-words text-sm">{item.text}</p>
            {item.images.length > 0 && <div className="flex flex-wrap gap-2">{item.images.map((src) => <OptimizedImage key={src} src={src} alt="" className="size-20 rounded-xl object-cover" />)}</div>}
            {item.reason && <p className="text-xs text-destructive">审核说明：{item.reason}</p>}
            <div className="flex flex-wrap gap-2">
              {!item.isReview && <ActionDialog trigger="通过" title={`通过这条${names[kind]}`} reason={false} onConfirm={() => act(adminService.review(kind, item.id, true))} />}
              <ActionDialog trigger={item.isReview ? "撤回公开" : "驳回"} title={`${item.isReview ? "撤回" : "驳回"}这条${names[kind]}`} onConfirm={(reason) => act(adminService.review(kind, item.id, false, reason))} />
              {kind === "Post" && tags.data && <TagDialog item={item} tags={tags.data} onSave={(tagId) => act(adminService.updatePostTag(item.id, { tagId }))} />}
              <ActionDialog trigger="删除" danger title={`删除这条${names[kind]}`} description="删除后不可恢复。" reason={false}
                onConfirm={() => act(kind === "Post" ? adminService.deletePost(item.id) : kind === "Comment" ? adminService.deleteComment(item.id) : adminService.deleteTeacherComment(item.id))} />
            </div>
          </li>
        ))}
      </ul>
      <Pager page={page} hasNext={data?.hasNextPage ?? false} onChange={setPage} />
    </div>
  )
}

function TagDialog({ item, tags, onSave }: { item: Item; tags: PostTagDto[]; onSave: (tagId: string | null) => Promise<unknown> }) {
  const [tagId, setTagId] = useState(item.tagId ?? "")
  return (
    <ActionDialog trigger="标签" title="调整标签" reason={false} onConfirm={() => onSave(tagId || null)}>
      <SelectField label="标签" value={tagId} onChange={setTagId} options={[["", "无标签"], ...tags.map((tag) => [tag.id, tag.isActive ? tag.name : `${tag.name}（停用）`] as const)]} />
    </ActionDialog>
  )
}
