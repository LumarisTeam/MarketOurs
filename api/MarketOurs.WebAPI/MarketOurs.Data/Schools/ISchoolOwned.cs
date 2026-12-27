namespace MarketOurs.Data.Schools;

/// <summary>
/// 归属唯一学校的校内数据。SchoolId 由当前上下文写入，之后不可更改；
/// 全局查询过滤器、写入校验与复合外键都依赖此接口。
/// </summary>
public interface ISchoolOwned
{
    string SchoolId { get; set; }
}
