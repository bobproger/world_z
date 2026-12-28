using System;

namespace Shashki.Core;

/// <summary>Недопустимое значение конфигурации. Текст всегда называет поле, значение и допустимый диапазон.</summary>
public sealed class ConfigException : Exception
{
    public ConfigException(string message) : base(message) { }
}

/// <summary>Проверки диапазонов с понятной диагностикой.</summary>
public static class Check
{
    public static double Range(double value, double min, double max, string field, string unit = "")
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max)
            throw new ConfigException($"Параметр «{field}» = {value}{(unit.Length > 0 ? " " + unit : "")}: допустимо от {min} до {max}.");
        return value;
    }

    public static int Range(int value, int min, int max, string field)
    {
        if (value < min || value > max)
            throw new ConfigException($"Параметр «{field}» = {value}: допустимо от {min} до {max}.");
        return value;
    }

    public static T NotNull<T>(T value, string field) where T : class
        => value ?? throw new ConfigException($"Параметр «{field}» не задан (null).");

    public static T[] NotEmpty<T>(T[] value, string field)
    {
        if (value == null || value.Length == 0)
            throw new ConfigException($"Список «{field}» пуст.");
        return value;
    }
}
