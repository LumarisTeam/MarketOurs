using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using MarketOurs.DataAPI.Attributes;
using MarketOurs.DataAPI.Configs;

namespace MarketOurs.WebAPI.Services;

/// <summary>
/// 数据脱敏服务
/// </summary>
public class DataMaskingService(MaskingConfig config)
{
    /// <summary>
    /// 对对象进行脱敏处理
    /// </summary>
    /// <param name="obj">要脱敏的对象</param>
    /// <returns>脱敏后的对象</returns>
    public object MaskData(object? obj)
    {
        if (obj == null || !config.Enabled)
            return obj!;

        var type = obj.GetType();

        // 处理基本类型
        if (type.IsPrimitive || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime))
        {
            return obj;
        }

        // 处理集合类型
        if (obj is System.Collections.IEnumerable enumerable)
        {
            var list = new List<object>();
            foreach (var item in enumerable)
            {
                if (item != null)
                {
                    list.Add(MaskData(item));
                }
            }

            return list;
        }

        // 处理对象类型
        var maskedObj = Activator.CreateInstance(type);
        if (maskedObj == null)
        {
            return obj;
        }

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var property in properties)
        {
            var value = property.GetValue(obj);
            if (value == null)
                continue;

            var maskedValue = MaskProperty(value, property);
            property.SetValue(maskedObj, maskedValue);
        }

        return maskedObj;
    }

    /// <summary>
    /// 对属性进行脱敏处理
    /// </summary>
    /// <param name="value">属性值</param>
    /// <param name="property">属性信息</param>
    /// <returns>脱敏后的属性值</returns>
    private object MaskProperty(object value, PropertyInfo property)
    {
        // 检查是否有脱敏特性
        var maskingAttr = property.GetCustomAttribute<MaskingAttribute>();
        if (maskingAttr != null)
        {
            return ApplyMasking(value.ToString(), maskingAttr.Type, maskingAttr.CustomRegex,
                maskingAttr.ReplacePattern);
        }

        // 只按字段名脱敏；其他字符串（ID、头像、简介等）即使内容像手机号或邮箱也原样返回
        if (value is string text)
        {
            return MaskField(property.Name, text);
        }

        // 递归处理复杂类型
        if (!property.PropertyType.IsPrimitive && property.PropertyType != typeof(string) &&
            property.PropertyType != typeof(decimal) && property.PropertyType != typeof(DateTime))
        {
            return MaskData(value);
        }

        return value;
    }

    /// <summary>
    /// 按字段名匹配脱敏规则（不区分大小写，兼容 JSON 驼峰命名），未匹配时原样返回
    /// </summary>
    private string MaskField(string fieldName, string value)
    {
        var rule = config.Rules
            .FirstOrDefault(r => string.Equals(r.Key, fieldName, StringComparison.OrdinalIgnoreCase)).Value;
        return rule is { Enabled: true }
            ? ApplyMasking(value, rule.Type, rule.CustomRegex, rule.ReplacePattern)
            : value;
    }

    /// <summary>
    /// 应用脱敏规则
    /// </summary>
    /// <param name="input">输入字符串</param>
    /// <param name="type">脱敏类型</param>
    /// <param name="customRegex">自定义正则表达式</param>
    /// <param name="replacePattern">替换模式</param>
    /// <returns>脱敏后的字符串</returns>
    public string ApplyMasking(string? input, MaskingType type, string? customRegex = null,
        string? replacePattern = null)
    {
        // 密码类型特殊处理，无论输入是否为空都返回******
        if (type == MaskingType.Password)
        {
            return "******";
        }

        if (string.IsNullOrEmpty(input))
            return input ?? string.Empty;

        switch (type)
        {
            case MaskingType.PhoneNumber:
                return Regex.Replace(input, @"1([3-9])\d{9}", match =>
                {
                    var fullMatch = match.Value;
                    return $"{fullMatch.Substring(0, 3)}****{fullMatch.Substring(7)}";
                });
            case MaskingType.IdCard:
                return Regex.Replace(input, @"([1-9]\d{5})(\d{8})(\d{2})([\dXx])",
                    match => $"{match.Groups[1].Value}***********{match.Groups[4].Value}");
            case MaskingType.BankCard:
                return Regex.Replace(input, @"(\d{4})(\d+)(\d{4})", "$1********$3");
            case MaskingType.Email:
                return Regex.Replace(input, @"([a-zA-Z0-9._%+-]{1,2})[a-zA-Z0-9._%+-]*(@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,})",
                    "$1****$2");
            case MaskingType.Name:
                if (input.Length == 1)
                    return input;
                return input[0] + new string('*', input.Length - 1);
            case MaskingType.Address:
                // 简单实现：保留前4个字符，其余替换为*（可根据实际需求优化）
                return input.Length <= 4 ? input : input.Substring(0, 4) + new string('*', input.Length - 4);
            case MaskingType.CustomRegex:
                if (!string.IsNullOrEmpty(customRegex) && !string.IsNullOrEmpty(replacePattern))
                {
                    return Regex.Replace(input, customRegex, replacePattern);
                }

                return input;
            default:
                return input;
        }
    }

    /// <summary>
    /// 对JSON字符串进行脱敏处理
    /// </summary>
    /// <param name="json">JSON字符串</param>
    /// <returns>脱敏后的JSON字符串</returns>
    public string MaskJson(string json)
    {
        if (string.IsNullOrEmpty(json) || !config.Enabled)
            return json;

        using var doc = JsonDocument.Parse(json);
        var maskedDoc = MaskJsonElement(doc.RootElement, string.Empty);

        var serialized = JsonSerializer.Serialize(maskedDoc, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        });

        return serialized;
    }

    /// <summary>
    /// 对JSON元素进行脱敏处理
    /// </summary>
    /// <param name="element">JSON元素</param>
    /// <param name="fieldName">元素所属的字段名；数组元素沿用数组的字段名</param>
    /// <returns>脱敏后的JSON元素</returns>
    private object? MaskJsonElement(JsonElement element, string fieldName)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var obj = new Dictionary<string, object?>();
                foreach (var property in element.EnumerateObject())
                {
                    var maskedValue = MaskJsonElement(property.Value, property.Name);
                    obj[property.Name] = maskedValue;
                }

                return obj;
            case JsonValueKind.Array:
                var array = element.EnumerateArray().Select(item => MaskJsonElement(item, fieldName)).ToList();
                return array;
            case JsonValueKind.String:
                return MaskField(fieldName, element.GetString()!);
            case JsonValueKind.Number:
                // 保留原始数字文本；联系方式字段若以数字返回同样脱敏
                var raw = element.GetRawText();
                var masked = MaskField(fieldName, raw);
                return masked == raw ? element : masked;
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.Null:
                return null;
            default:
                return element.ToString();
        }
    }
}