namespace Store.Tests.Api;

/// <summary>
/// בדיקות שאוספות את הלוג רצות אחת אחרי השנייה: Serilog רושם Logger גלובלי, ושני שרתי בדיקה במקביל היו כותבים כל אחד
/// לאוסף של השני.
/// </summary>
[CollectionDefinition(Name)]
public sealed class LoggingCollection
{
    public const string Name = "Logging";
}
