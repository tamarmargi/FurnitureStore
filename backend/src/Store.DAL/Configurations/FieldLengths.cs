namespace Store.DAL.Configurations;

/// <summary>אורכי שדות טקסט משותפים, כדי שאותו סוג שדה יקבל אותו אורך בכל הטבלאות.</summary>
internal static class FieldLengths
{
    public const int Name = 200;
    public const int Slug = 200;
    public const int Sku = 64;
    public const int Url = 500;
    public const int SeoTitle = 200;
    public const int SeoDescription = 500;
    public const int ShortText = 500;
    public const int Phone = 20;
    public const int Email = 256;
    public const int City = 100;
    public const int Street = 200;
    public const int Floor = 20;
    public const int UserName = 256;
}
