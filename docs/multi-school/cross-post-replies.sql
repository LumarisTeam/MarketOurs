-- 只读检查：列出父评论属于另一帖子的历史评论（PostgreSQL 与 SQLite 通用）。
-- 仅用于迁移前盘点，不自动修改或删除任何记录；请在只读事务中执行。
SELECT c."Id"              AS comment_id,
       c."PostId"          AS comment_post_id,
       c."ParentCommentId" AS parent_comment_id,
       p."PostId"          AS parent_post_id,
       c."CreatedAt"       AS created_at
FROM comments AS c
JOIN comments AS p ON p."Id" = c."ParentCommentId"
WHERE p."PostId" <> c."PostId"
ORDER BY c."CreatedAt", c."Id"
