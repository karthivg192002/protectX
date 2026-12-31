using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace protectZ.application.Common.Persistence;

public static class EnumText
{
    /// <summary>Stores an enum as snake_case text with a CHECK constraint.</summary>
    public static void HasEnumText<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> entity, Expression<Func<TEntity, TEnum>> property)
        where TEntity : class where TEnum : struct, Enum
        => HasEnumText<TEntity, TEnum>(entity, entity.Property(property).Metadata);

    /// <summary>The same for a column that may be null.</summary>
    public static void HasEnumText<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> entity, Expression<Func<TEntity, TEnum?>> property)
        where TEntity : class where TEnum : struct, Enum
        => HasEnumText<TEntity, TEnum>(entity, entity.Property(property).Metadata);

    private static void HasEnumText<TEntity, TEnum>(EntityTypeBuilder<TEntity> entity, IMutableProperty property)
        where TEntity : class where TEnum : struct, Enum
    {
        property.SetValueConverter(new ValueConverter<TEnum, string>(value => ToText(value), text => FromText<TEnum>(text)));
        var table = entity.Metadata.GetTableName();
        var column = JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name);
        var allowed = string.Join(", ", Enum.GetValues<TEnum>().Select(v => $"'{ToText(v)}'"));
        entity.ToTable(t => t.HasCheckConstraint($"ck_{table}_{column}", $"{column} IN ({allowed})"));
    }

    public static string ToText<TEnum>(TEnum value) where TEnum : struct, Enum =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    /// <summary>Null for text that is not a value of the enum.</summary>
    public static TEnum? TryParse<TEnum>(string text) where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Where(v => ToText(v) == text).Select(v => (TEnum?)v).SingleOrDefault();

    private static TEnum FromText<TEnum>(string text) where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Single(v => ToText(v) == text);
}
