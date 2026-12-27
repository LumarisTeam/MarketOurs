using System.Threading.Channels;

namespace MarketOurs.DataAPI.Services.Background;

/// <param name="SchoolId">所属学校；缺失的消息会被消费者隔离，不会归入默认学校</param>
public record ReviewMessage(string TargetId, ReviewType Type, string SchoolId = "");

public enum ReviewType
{
    Post,
    Comment,
    TeacherComment
}

public class ReviewMessageQueue
{
    private readonly Channel<ReviewMessage> _channel = Channel.CreateUnbounded<ReviewMessage>();

    public async ValueTask EnqueueAsync(ReviewMessage message)
    {
        await _channel.Writer.WriteAsync(message);
    }

    public IAsyncEnumerable<ReviewMessage> DequeueAllAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAllAsync(cancellationToken);
    }
}
