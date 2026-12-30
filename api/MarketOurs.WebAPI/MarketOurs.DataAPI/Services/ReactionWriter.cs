using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Services;

/// <summary>在调用方事务中同步更新关系与计数。事件重放设置终态，直接写入则按当前关系切换。</summary>
internal static class ReactionWriter
{
    public static async Task<(bool Like, bool Dislike)> ApplyAsync(MarketContext context, bool isPost, string id,
        string memberId, ActionType? state, bool toggle, CancellationToken ct)
    {
        var (like, dislike) = (state == ActionType.Like, state == ActionType.Dislike);
        if (isPost)
        {
            var liked = await context.PostLikes.AnyAsync(l => l.PostId == id && l.MemberId == memberId, ct);
            var disliked = await context.PostDislikes.AnyAsync(l => l.PostId == id && l.MemberId == memberId, ct);
            if (toggle)
            {
                like &= !liked;
                dislike &= !disliked;
            }
            if (like && !liked) context.PostLikes.Add(new PostLikeModel { PostId = id, MemberId = memberId });
            if (dislike && !disliked) context.PostDislikes.Add(new PostDislikeModel { PostId = id, MemberId = memberId });
            if (!like && liked) await context.PostLikes.Where(l => l.PostId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
            if (!dislike && disliked) await context.PostDislikes.Where(l => l.PostId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
            var (up, down) = (Delta(liked, like), Delta(disliked, dislike));
            if (up != 0 || down != 0)
                await context.Posts.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Likes, p => p.Likes + up).SetProperty(p => p.Dislikes, p => p.Dislikes + down), ct);
        }
        else
        {
            var liked = await context.CommentLikes.AnyAsync(l => l.CommentId == id && l.MemberId == memberId, ct);
            var disliked = await context.CommentDislikes.AnyAsync(l => l.CommentId == id && l.MemberId == memberId, ct);
            if (toggle)
            {
                like &= !liked;
                dislike &= !disliked;
            }
            if (like && !liked) context.CommentLikes.Add(new CommentLikeModel { CommentId = id, MemberId = memberId });
            if (dislike && !disliked) context.CommentDislikes.Add(new CommentDislikeModel { CommentId = id, MemberId = memberId });
            if (!like && liked) await context.CommentLikes.Where(l => l.CommentId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
            if (!dislike && disliked) await context.CommentDislikes.Where(l => l.CommentId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
            var (up, down) = (Delta(liked, like), Delta(disliked, dislike));
            if (up != 0 || down != 0)
                await context.Commits.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.Likes, c => c.Likes + up).SetProperty(c => c.Dislikes, c => c.Dislikes + down), ct);
        }

        return (like, dislike);

        static int Delta(bool before, bool after) => (after ? 1 : 0) - (before ? 1 : 0);
    }
}
