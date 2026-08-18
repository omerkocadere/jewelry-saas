using System.Text;
using System.Text.Json;
using KuyumSmart.Tools.CloneToTenant1;
using static KuyumSmart.Tools.CloneToTenant1.CloneSettings;

// KuyumSmartTest / tenant 2 (anonimlestirilmis) urunlerini prod / tenant 1'e kopyalar.
//
//   dotnet run --project tools/demo-data/CloneToTenant1                 # plani basar, yazmaz
//   dotnet run --project tools/demo-data/CloneToTenant1 -- --commit     # yazar (onay sorar)
//   dotnet run --project tools/demo-data/CloneToTenant1 -- --undo       # son kosuyu geri alir
//
// Kaynak baglantiya tek bir yazma ifadesi gitmez; hedefte yalnizca tenant 1 satirlari eklenir.

Console.OutputEncoding = Encoding.UTF8;

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

try
{
    var commit = args.Contains("--commit");
    var undo = args.Contains("--undo");
    var force = args.Contains("--force");

    if (commit && undo)
        throw new InvalidOperationException("--commit ve --undo birlikte kullanilamaz.");

    var repoRoot = Workspace.FindRepoRoot();
    var envPath = Workspace.EnvPath(repoRoot);
    var statePath = Workspace.StatePath(repoRoot);

    var prodConnection = Workspace.ResolveConnectionString(envPath, "ProdConnection", ExpectedProdDatabase);
    var testConnection = Workspace.ResolveConnectionString(envPath, "TestConnection", ExpectedTestDatabase);

    var writer = new CloneWriter(prodConnection, TargetTenantId);

    if (undo)
        return await UndoAsync(writer, statePath, force, jsonOptions);

    return await CloneAsync(
        new SourceReader(testConnection, SourceTenantId),
        new TargetReader(prodConnection, TargetTenantId),
        writer,
        statePath,
        commit,
        force,
        jsonOptions
    );
}
catch (Exception ex)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine($"BASARISIZ: {ex.Message}");
    Console.Error.WriteLine("Yazma islemi tek transaction icinde kosar — prod'da hicbir degisiklik kalmadi.");
    return 1;
}

static async Task<int> CloneAsync(
    SourceReader source,
    TargetReader target,
    CloneWriter writer,
    string statePath,
    bool commit,
    bool force,
    JsonSerializerOptions jsonOptions
)
{
    Console.WriteLine();
    Console.WriteLine($"Kaynak : {ExpectedTestDatabase} / tenant {SourceTenantId}  (yalnizca okunur)");
    Console.WriteLine($"Hedef  : {ExpectedProdDatabase} / tenant {TargetTenantId}");
    Console.WriteLine();

    var sourceProducts = await source.ReadProductsAsync();
    if (sourceProducts.Count == 0)
        throw new InvalidOperationException($"DURDURULDU: kaynak tenant {SourceTenantId} icinde urun yok.");

    var sourceStores = await source.ReadStoresAsync();
    var sourceUsers = await source.ReadUsersAsync();
    var targetState = await target.ReadAsync();

    var storeAssignments = CloneMapper.AssignStores(sourceStores, targetState.Stores, sourceProducts);
    var userMappings = CloneMapper.AssignUsers(sourceUsers, targetState.Users, sourceProducts);
    var userMap = userMappings.ToDictionary(m => m.Source.Id, m => m.Target);

    var mapper = new CloneMapper(TargetTenantId);

    // Onizleme icin: henuz acilmamis magazalar gecici -1 alir. Kod araliklari ve
    // ShortCode'lar magaza Id'sine bagli olmadigi icin onizleme birebir gecerli.
    var previewStoreMap = storeAssignments.ToDictionary(a => a.Source.Id, a => a.TargetStoreId ?? -1);
    var previewFirstId = await writer.PeekNextIdAsync();

    var preview = mapper.Transform(
        sourceProducts,
        previewStoreMap,
        userMap,
        targetState.CategoriesById,
        targetState.CodeSequenceByCategory,
        previewFirstId
    );

    var plan = new ClonePlan
    {
        SourceProducts = sourceProducts,
        StoreAssignments = storeAssignments,
        UserMappings = userMappings,
        CodeRanges = preview.CodeRanges,
        NewCountersByCategory = preview.NewCounters,
    };

    PrintPlan(plan, targetState, preview, previewFirstId);

    if (!commit)
    {
        Console.WriteLine();
        Console.WriteLine("--dry-run (varsayilan) — prod'a hicbir sey yazilmadi.");
        Console.WriteLine("Yazmak icin: dotnet run --project tools/demo-data/CloneToTenant1 -- --commit");
        return 0;
    }

    if (!Confirm($"'{ExpectedProdDatabase}' uzerinde tenant {TargetTenantId}'e {plan.ProductCount} urun EKLENECEK.", force))
        return 0;

    Console.WriteLine();
    Console.WriteLine("Id araligi ayriliyor...");
    var firstProductId = await writer.ReserveIdRangeAsync(plan.ProductCount);
    Console.WriteLine($"  Id {firstProductId} .. {firstProductId + plan.ProductCount - 1}");
    Console.WriteLine();

    var result = await writer.WriteAsync(plan, mapper, targetState, userMap, firstProductId);

    await File.WriteAllTextAsync(statePath, JsonSerializer.Serialize(result.State, jsonOptions));

    Console.WriteLine();
    Console.WriteLine("TAMAM.");
    Console.WriteLine($"  Tenant {TargetTenantId} urun sayisi: {targetState.ProductCount} -> {targetState.ProductCount + result.State.ProductCount}");
    Console.WriteLine($"  Geri alma durumu: {statePath}");
    Console.WriteLine();
    Console.WriteLine("Sonraki adimlar:");
    Console.WriteLine("  1. SuperAdmin ile onbellegi bosalt (backend restart GEREKMEZ, tenant 2 etkilenmez):");
    Console.WriteLine($"       DELETE /api/CacheManagement/tags/t:{TargetTenantId}:tenant-report");
    Console.WriteLine($"       DELETE /api/CacheManagement/tags/t:{TargetTenantId}:sales-report");
    Console.WriteLine($"       DELETE /api/CacheManagement/tags/t:{TargetTenantId}:stores");
    Console.WriteLine("  2. Geri almak icin: dotnet run --project tools/demo-data/CloneToTenant1 -- --undo");

    return 0;
}

static async Task<int> UndoAsync(CloneWriter writer, string statePath, bool force, JsonSerializerOptions jsonOptions)
{
    if (!File.Exists(statePath))
        throw new InvalidOperationException($"Geri alinacak kosu yok ({statePath} bulunamadi).");

    var state =
        JsonSerializer.Deserialize<CloneState>(await File.ReadAllTextAsync(statePath), jsonOptions)
        ?? throw new InvalidOperationException($"{statePath} okunamadi.");

    Console.WriteLine();
    Console.WriteLine($"Geri alinacak kosu : {state.CompletedAtUtc}");
    Console.WriteLine($"Tenant             : {state.TenantId}");
    Console.WriteLine($"Urun Id araligi    : {state.FirstProductId} .. {state.LastProductId} ({state.ProductCount} satir)");
    Console.WriteLine($"Acilan magaza      : {(state.CreatedStoreId is { } id ? id.ToString() : "-")}");

    if (!Confirm($"Bu {state.ProductCount} urun prod'dan SILINECEK.", force))
        return 0;

    Console.WriteLine();
    await writer.UndoAsync(state);

    File.Delete(statePath);

    Console.WriteLine();
    Console.WriteLine("TAMAM — kosu geri alindi.");
    Console.WriteLine("Onbellegi de bosaltmayi unutma (t:1:tenant-report, t:1:sales-report, t:1:stores).");

    return 0;
}

static void PrintPlan(ClonePlan plan, TargetState target, TransformResult preview, int firstId)
{
    var sold = plan.SourceProducts.Count(p => p.SoldAt is not null);
    var active = plan.SourceProducts.Count(p => p is { State: 1, IsDeleted: false });
    var minSold = plan.SourceProducts.Where(p => p.SoldAt is not null).Min(p => p.SoldAt);
    var maxSold = plan.SourceProducts.Where(p => p.SoldAt is not null).Max(p => p.SoldAt);

    Console.WriteLine($"Hedef tenant       : {target.TenantName}");
    Console.WriteLine($"Mevcut urun        : {target.ProductCount}");
    Console.WriteLine($"Eklenecek urun     : {plan.ProductCount}  (aktif {active}, satilmis {sold})");
    Console.WriteLine($"Satis araligi      : {minSold:yyyy-MM-dd} .. {maxSold:yyyy-MM-dd}");
    Console.WriteLine($"Yeni Id araligi    : {firstId} .. {firstId + plan.ProductCount - 1}");
    Console.WriteLine($"Diger tenant urunu : {target.OtherTenantProductCount}  (degismeyecek)");

    Console.WriteLine();
    Console.WriteLine("Magaza eslemesi:");
    foreach (var a in plan.StoreAssignments)
    {
        var arrow = a.TargetStoreId is { } id ? $"-> {id} {a.TargetStoreName}" : $"-> YENI '{a.TargetStoreName}'";
        Console.WriteLine($"  {a.Source.Id,4} {a.Source.Name,-20} {arrow,-28} ({a.ProductCount} urun)");
    }

    Console.WriteLine();
    Console.WriteLine("Kullanici eslemesi (satis sayisina gore):");
    foreach (var m in plan.UserMappings)
        Console.WriteLine($"  {m.Source.FullName,-20} -> {m.Target.FullName,-20} (satis {m.SaleCount}, ekleyen {m.CreatedCount})");

    Console.WriteLine();
    Console.WriteLine("Uretilecek urun kodlari:");
    foreach (var r in plan.CodeRanges)
        Console.WriteLine($"  {r.CategoryCode}  {r.First} .. {r.Last}  ({r.Count} adet)");

    Console.WriteLine();
    Console.WriteLine("Ornek satirlar:");
    foreach (var row in preview.Rows.Take(3))
    {
        Console.WriteLine(
            $"  Id {row.Id} | {row.Code} | {row.ShortCode} | store {row.StoreId} | {row.ProductName} | satici: {row.SoldByUserFullName ?? "-"}"
        );
    }
}

static bool Confirm(string warning, bool force)
{
    Console.WriteLine();
    Console.WriteLine(warning);
    Console.WriteLine("Tenant 2'ye ve diger tenantlara hicbir sey yazilmayacak.");

    if (force)
        return true;

    Console.Write("Devam etmek icin EVET yaz: ");
    var answer = Console.ReadLine();

    if (!string.Equals(answer?.Trim(), "EVET", StringComparison.Ordinal))
    {
        Console.WriteLine("Iptal edildi.");
        return false;
    }

    return true;
}
