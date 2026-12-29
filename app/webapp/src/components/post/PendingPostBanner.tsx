import { AlertCircle, Loader2, RotateCw, X } from 'lucide-react';
import {
  dismissPostPublish,
  retryPostPublish,
  usePendingPosts,
  type PendingPostTask,
} from '@/lib/postPublishQueue';
import { Button } from '@/components/ui/button';

function statusText(task: PendingPostTask): string {
  switch (task.status) {
    case 'compressing':
      return '正在处理图片…';
    case 'uploading':
      return `正在上传图片 ${Math.round(task.progress * 100)}%`;
    case 'publishing':
      return '正在发帖…';
    case 'failed':
      return '发布失败';
  }
}

export function PendingPostBanner({ tagId }: { tagId?: string }) {
  const pendingPosts = usePendingPosts();
  const visible = tagId
    ? pendingPosts.filter((task) => task.tagId === tagId)
    : pendingPosts;

  if (visible.length === 0) return null;

  return (
    <div className="space-y-3" aria-live="polite">
      {visible.map((task) => {
        const isFailed = task.status === 'failed';
        const thumbs = task.previewUrls.slice(0, 3);
        const extraCount = task.previewUrls.length - thumbs.length;

        return (
          <div
            key={task.id}
            className={`rounded-3xl border p-4 sm:p-5 transition-all animate-in fade-in slide-in-from-top-2 duration-200 ${
              isFailed
                ? 'border-destructive/30 bg-destructive/5'
                : 'border-primary/20 bg-card shadow-sm'
            }`}
          >
            <div className="flex items-start gap-3">
              <div className="mt-0.5 shrink-0">
                {isFailed ? (
                  <AlertCircle size={18} className="text-destructive" />
                ) : (
                  <Loader2 size={18} className="animate-spin text-primary" />
                )}
              </div>

              <div className="min-w-0 flex-1 space-y-2">
                <div className="flex items-center justify-between gap-2">
                  <div className="flex items-center gap-2 min-w-0">
                    <span
                      className={`text-xs font-semibold shrink-0 ${
                        isFailed ? 'text-destructive' : 'text-primary'
                      }`}
                    >
                      {statusText(task)}
                    </span>
                    {task.tagName ? (
                      <span className="truncate rounded-full bg-secondary px-2 py-0.5 text-[11px] text-muted-foreground">
                        {task.tagName}
                      </span>
                    ) : null}
                  </div>

                  {isFailed ? (
                    <div className="flex items-center gap-1 shrink-0">
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        onClick={() => retryPostPublish(task.id)}
                        className="h-7 rounded-xl px-2.5 text-xs gap-1"
                      >
                        <RotateCw size={12} />
                        重试
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        onClick={() => dismissPostPublish(task.id)}
                        className="h-7 w-7 rounded-xl text-muted-foreground hover:text-destructive"
                        title="取消"
                      >
                        <X size={14} />
                      </Button>
                    </div>
                  ) : null}
                </div>

                <p className="text-sm font-semibold text-foreground truncate">
                  {task.title}
                </p>

                {task.error && isFailed ? (
                  <p className="text-xs text-destructive/90 line-clamp-2">
                    {task.error}
                  </p>
                ) : null}

                {thumbs.length > 0 ? (
                  <div className="flex items-center gap-2 pt-0.5">
                    {thumbs.map((url, idx) => (
                      <div
                        key={url}
                        className="relative h-12 w-12 overflow-hidden rounded-xl border border-border/40 bg-muted"
                      >
                        <img
                          src={url}
                          alt=""
                          className="h-full w-full object-cover"
                        />
                        {idx === thumbs.length - 1 && extraCount > 0 ? (
                          <div className="absolute inset-0 flex items-center justify-center bg-black/50 text-xs font-semibold text-white">
                            +{extraCount}
                          </div>
                        ) : null}
                      </div>
                    ))}
                  </div>
                ) : null}

                {!isFailed ? (
                  <div className="h-1.5 w-full overflow-hidden rounded-full bg-secondary">
                    <div
                      className="h-full rounded-full bg-primary transition-all duration-300 ease-out"
                      style={{
                        width: `${Math.max(
                          8,
                          Math.round(
                            (task.status === 'compressing'
                              ? 0.08
                              : task.status === 'publishing'
                                ? 0.98
                                : task.progress) * 100,
                          ),
                        )}%`,
                      }}
                    />
                  </div>
                ) : null}
              </div>
            </div>
          </div>
        );
      })}
    </div>
  );
}
