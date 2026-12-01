using System;

public static class CatalogContractChecks
{
    private static int checks;

    public static void Main()
    {
        Catalog().Validate();
        checks++;
        GameContentCatalog typed = Catalog();
        typed.assets = new[]
        {
            new ContentAsset { key = "ui/panel", kind = "object", address = "panel.png", bundle = "main" },
            new ContentAsset { key = "ui/panel", kind = "text", address = "panel.txt", bundle = "main" }
        };
        typed.Validate();
        checks++;
        Reject(catalog => catalog.bundles[0].file = "../outside.bundle");
        Reject(catalog => catalog.bundles[0].file = "https://unrelated.example/asset");
        Reject(catalog => catalog.bundles[0].dependencies = new[] { "missing" });
        Reject(catalog => catalog.bundles[0].dependencies = new[] { "main" });
        Reject(catalog => catalog.bundles[0].hash = "bad");
        Reject(catalog => catalog.bundles[0].sha256 = "bad");
        Reject(catalog => catalog.bundles = new[] { Bundle("main"), Bundle("main") });
        Reject(catalog => catalog.assets = new[]
        {
            new ContentAsset { key = "same", kind = "object", address = "first", bundle = "main" },
            new ContentAsset { key = "same", kind = "object", address = "second", bundle = "main" }
        });
        Reject(catalog => catalog.assets = new[] { new ContentAsset { key = "item", address = "item", bundle = "missing" } });
        Reject(catalog =>
        {
            ContentBundle main = Bundle("main");
            ContentBundle shared = Bundle("shared");
            main.dependencies = new[] { "shared" };
            shared.dependencies = new[] { "main" };
            catalog.bundles = new[] { main, shared };
        });
        Console.WriteLine("PASS: " + checks + " catalog contract checks.");
    }

    private static GameContentCatalog Catalog() => new GameContentCatalog
    {
        contentVersion = "test-01", platform = "WebGL", bundles = new[] { Bundle("main") }
    };

    private static ContentBundle Bundle(string name) => new ContentBundle
    {
        name = name, file = name + ".bundle", size = 1,
        hash = new string('a', 32), sha256 = new string('b', 64)
    };

    private static void Reject(Action<GameContentCatalog> change)
    {
        GameContentCatalog catalog = Catalog();
        change(catalog);
        try { catalog.Validate(); }
        catch (InvalidOperationException) { checks++; return; }
        throw new Exception("Invalid catalog was accepted.");
    }
}
