using System.Text.Json.Nodes;

namespace Demo;

internal sealed record Place(string Name, double Lat, double Lng);

internal sealed record City(Guid Id, Guid ZoneId, string Name, double Share, (double Lat, double Lng)[] Area, Place[] Places);

/// <summary>Where the demo happens. Place names are real, their positions approximate, and every person is invented.</summary>
internal static class DemoWorld
{
    public static readonly City[] Cities =
    [
        new(Guid.Parse("3c9b7c0e-5a0d-4c53-9a51-8f2d8c0e7a11"), Guid.Parse("9d2e7a44-13c8-4f6e-8b7a-61c5d2f0aa01"), "صنعاء", .62, [],
        [
            new("ميدان التحرير", 15.3540, 44.2060), new("باب اليمن", 15.3475, 44.2140), new("شارع حدة", 15.3180, 44.1860),
            new("جامعة صنعاء", 15.3620, 44.1830), new("شارع الستين", 15.3650, 44.1650), new("ميدان السبعين", 15.3250, 44.2050),
            new("شميلة", 15.2980, 44.2130), new("الحصبة", 15.3860, 44.2070), new("الروضة", 15.4200, 44.2150),
            new("شعوب", 15.3720, 44.2220), new("مذبح", 15.3750, 44.1550), new("مستشفى الثورة", 15.3490, 44.2200),
            new("بيت بوس", 15.2750, 44.1950), new("مطار صنعاء", 15.4600, 44.2190), new("شارع تعز", 15.3200, 44.2250),
        ]),
        new(Guid.Parse("3c9b7c0e-5a0d-4c53-9a51-8f2d8c0e7a12"), Guid.Parse("9d2e7a44-13c8-4f6e-8b7a-61c5d2f0aa02"), "عدن", .23,
            [(12.74, 44.92), (12.93, 44.92), (12.93, 45.08), (12.74, 45.08)],
        [
            new("كريتر", 12.7850, 45.0300), new("المعلا", 12.7900, 45.0080), new("التواهي", 12.7880, 44.9850),
            new("خور مكسر", 12.8150, 45.0300), new("الشيخ عثمان", 12.8700, 44.9900), new("المنصورة", 12.8550, 44.9750),
            new("مطار عدن", 12.8290, 45.0280), new("دار سعد", 12.8950, 44.9850),
        ]),
        new(Guid.Parse("3c9b7c0e-5a0d-4c53-9a51-8f2d8c0e7a13"), Guid.Parse("9d2e7a44-13c8-4f6e-8b7a-61c5d2f0aa03"), "تعز", .15,
            [(13.52, 43.92), (13.66, 43.92), (13.66, 44.12), (13.52, 44.12)],
        [
            new("شارع جمال", 13.5800, 44.0100), new("الحوبان", 13.6050, 44.0700), new("المسبح", 13.5770, 44.0050),
            new("بير باشا", 13.5750, 43.9750), new("صالة", 13.5700, 44.0400), new("جامعة تعز", 13.5700, 43.9850),
        ]),
    ];

    public static readonly (Guid Id, string Name, int Seats)[] Categories =
    [
        (Guid.Parse("5b1f0c52-6d0e-4b0c-9a53-0d5f0b7e1c01"), "اقتصادي", 4),
        (Guid.Parse("5b1f0c52-6d0e-4b0c-9a53-0d5f0b7e1c02"), "تاكسي", 4),
        (Guid.Parse("5b1f0c52-6d0e-4b0c-9a53-0d5f0b7e1c03"), "عائلي", 6),
    ];

    public static IReadOnlyList<(string, string, string, double, double)> Known { get; } =
        Cities.SelectMany((city, c) => city.Places.Select((p, i) => ($"demo-{c}-{i}", p.Name, $"{p.Name}، {city.Name}", p.Lat, p.Lng))).ToArray();

    /// <summary>The proposed catalogue of the repository, and the same prices in the other cities of the demo.</summary>
    public static string Catalog(string proposed)
    {
        var root = JsonNode.Parse(proposed, documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!;
        root["approved"] = true;
        var zones = root["zones"]!.AsArray(); var tariffs = root["tariffs"]!.AsArray();
        var first = tariffs.Select(t => t!.DeepClone()).ToArray();
        for (var c = 1; c < Cities.Length; c++)
        {
            var city = Cities[c];
            zones.Add(new JsonObject
            {
                ["id"] = city.ZoneId, ["cityId"] = city.Id, ["name"] = city.Name, ["enabled"] = true,
                ["polygon"] = new JsonArray(city.Area.Select(p => (JsonNode)new JsonArray(p.Lat, p.Lng)).ToArray()),
            });
            for (var t = 0; t < first.Length; t++)
            {
                var tariff = first[t].DeepClone();
                tariff["id"] = $"e4a86b10-7f25-4d39-a1c6-2b9d5c3e0f{c}{t + 1}";
                tariff["zoneId"] = city.ZoneId;
                tariffs.Add(tariff);
            }
        }
        return root.ToJsonString();
    }

    private static readonly string[] Given = ["أحمد", "محمد", "علي", "خالد", "سالم", "عبدالله", "ياسر", "فهد", "نبيل", "طارق", "وليد", "حمزة", "عمر", "ماجد", "أمين", "صلاح", "رامي", "بلال", "هاني", "جمال"];
    private static readonly string[] Women = ["أروى", "سارة", "نور", "مريم", "هدى", "أمل", "ريم", "فاطمة", "ابتسام", "إيمان", "رنا", "سمية"];
    private static readonly string[] Family = ["الصبري", "العنسي", "الحداد", "القدسي", "الشرعبي", "المقطري", "الأهدل", "باوزير", "السقاف", "الريمي", "الهمداني", "العريقي", "المخلافي", "بامطرف", "الكبسي", "العمري", "الذبحاني", "الأصبحي"];
    public static string Man(int i) => $"{Given[i % Given.Length]} {Given[(i / Given.Length + i * 7 + 3) % Given.Length]} {Family[(i * 5 + i / 3) % Family.Length]}";
    public static string Person(int i) => i % 3 == 1 ? $"{Women[i / 3 % Women.Length]} {Given[(i * 3 + 1) % Given.Length]} {Family[(i * 7 + 2) % Family.Length]}" : Man(i + 400);

    public static readonly (string Make, string Model, int Category)[] Cars =
    [
        ("هيونداي", "أكسنت", 0), ("تويوتا", "يارس", 0), ("كيا", "ريو", 0), ("نيسان", "صني", 0), ("تويوتا", "كورولا", 1),
        ("هيونداي", "إلنترا", 1), ("تويوتا", "كامري", 1), ("تويوتا", "إينوفا", 2), ("هيونداي", "H1", 2), ("كيا", "كارنفال", 2),
    ];
    public static readonly string[] Colors = ["أبيض", "فضي", "أسود", "رمادي", "أزرق", "أحمر"];

    public static double Meters((double Lat, double Lng) a, (double Lat, double Lng) b)
    {
        const double degree = Math.PI / 180;
        var h = Math.Pow(Math.Sin((b.Lat - a.Lat) * degree / 2), 2) + Math.Cos(a.Lat * degree) * Math.Cos(b.Lat * degree) * Math.Pow(Math.Sin((b.Lng - a.Lng) * degree / 2), 2);
        return 2 * 6371000 * Math.Asin(Math.Sqrt(h));
    }
}
