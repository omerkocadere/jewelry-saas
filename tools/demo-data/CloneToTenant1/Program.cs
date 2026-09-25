using System.Text;
using System.Text.Json;
using KuyumSmart.Tools.CloneToTenant1;
using static KuyumSmart.Tools.CloneToTenant1.CloneSettings;

// KuyumSmartTest / tenant 2 (anonimlestirilmis) urunlerini tenant 1'e (Goldman) kopyalar —
// prod'a ya da test DB'nin kendisine. Hedef her zaman acikca yazilir.
//
//   dotnet run --project tools/demo-data/CloneToTenant1 -- --target test              # plani basar, yazmaz
//   dotnet run --project tools/demo-data/CloneToTenant1 -- --target test --commit     # yazar (onay sorar)
//   dotnet run --project tools/demo-data/CloneToTenant1 -- --target test --undo       # son kosuyu geri alir
//
// Kaynak baglantiya tek bir yazma ifadesi gitmez; hedefte yalnizca tenant 1 satirlari eklenir.

Console.OutputEncoding = Encoding.UTF8;

try
{
    var commit = args.Contains("--commit");
    var undo = args.Contains("--undo");
    var force = args.Contains("--force");

    if (commit && undo)
        throw new InvalidOperationException("--commit ve --undo birlikte kullanilamaz.");

    var target = CloneTarget.FromArgs(args);

    var repoRoot = Workspace.FindRepoRoot();
    var envPath = Workspace.EnvPath(repoRoot);
    var statePath = Workspace.StatePath(repoRoot, target.StateFileName);

    var targetConnection = Workspace.ResolveConnectionString(envPath, target.ConnectionKey, target.Database);
    var sourceConnection = Workspace.ResolveConnectionString(envPath, SourceConnectionKey, SourceDatabase);

    var writer = new CloneWriter(targetConnection, target.TenantId);

    if (undo)
        return await UndoAsync(target, writer, statePath, force);

    return await CloneAsync(
        target,
        new SourceReader(sourceConnection, SourceTenantId),
        new TargetReader(targetConnection, target.TenantId),
        writer,
        statePath,
        commit,
        force
    );
}
catch (Exception ex)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine($"BASARISIZ: {ex.Message}");
    Console.Error.WriteLine("Yazma islemi tek transaction icinde kosar — hedefte hicbir degisiklik kalmadi.");
    return 1;
}

static async Task<int> CloneAsync(
    CloneTarget target,
    SourceReader source,
    TargetReader targetReader,
    CloneWriter writer,
    string statePath,
    bool commit,
    bool force
)
{
    Console.WriteLine();
    Console.WriteLine($"Kaynak : {SourceDatabase} / tenant {SourceTenantId}  (yalnizca okunur)");
    Console.WriteLine($"Hedef  : {target.Database} / tenant {target.TenantId}  ({target.Label})");
    Console.WriteLine();

    // Ikinci kopya ayni urunleri ikinci kez ekler ve ilkinin geri alma durumunu ezer — ilk kosu
    // artik geri alinamaz. Once --undo.
    if (File.Exists(statePath))
    {
        throw new InvalidOperationException(
            $"DURDURULDU: {target.Label} hedefinde geri alinmamis bir kosu var ({statePath}). Once --undo."
        );
    }

    var sourceProducts = await source.ReadProductsAsync();
    if (sourceProducts.Count == 0)
        throw new InvalidOperationException($"DURDURULDU: kaynak tenant {SourceTenantId} icinde urun yok.");

    var sourceStores = await source.ReadStoresAsync();
    var sourceUsers = await source.ReadUsersAsync();
    var targetState = await targetReader.ReadAsync();

    // Veritabani adi dogru olsa bile tenant 1'in kim oldugu restore ile degisebilir.
    if (!string.Equals(targetState.TenantName, target.TenantName, StringComparison.Ordinal))
    {
        throw new InvalidOperationException(
            $"DURDURULDU: {target.Database} / tenant {target.TenantId} '{targetState.TenantName}', "
                + $"'{target.TenantName}' bekleniyordu."
        );
    }

    var storeAssignments = CloneMapper.AssignStores(sourceStores, targetState.Stores, sourceProducts);
    var userMappings = CloneMapper.AssignUsers(sourceUsers, targetState.Users, sourceProducts);
    var userMap = userMappings.ToDictionary(m => m.Source.Id, m => m.Target);

    var mapper = new CloneMapper(target.TenantId);

    var plan = new ClonePlan
    {
        SourceProducts = sourceProducts,
        StoreAssignments = storeAssignments,
        UserMappings = userMappings,
        CodeRanges = [],
        NewCountersByCategory = new Dictionary<int, int>(),
    };

    var previewFirstId = await writer.PeekNextIdAsync();

    var preview = mapper.Transform(
        sourceProducts,
        plan.StoreMap,
        userMap,
        targetState.CategoriesById,
        targetState.CodeSequenceByCategory,
        previewFirstId
    );

    plan = plan with { CodeRanges = preview.CodeRanges, NewCountersByCategory = preview.NewCounters };

    PrintPlan(plan, targetState, preview, previewFirstId);

    if (!commit)
    {
        Console.WriteLine();
        Console.WriteLine($"--dry-run (varsayilan) — {target.Label} hedefine hicbir sey yazilmadi.");
        Console.WriteLine(
            $"Yazmak icin: dotnet run --project tools/demo-data/CloneToTenant1 -- --target {target.Label} --commit"
        );
        return 0;
    }

    if (!Confirm($"'{target.Database}' uzerinde tenant {target.TenantId}'e {plan.ProductCount} urun EKLENECEK.", force))
        return 0;

    Console.WriteLine();
    Console.WriteLine("Id araligi ayriliyor...");
    var firstProductId = await writer.ReserveIdRangeAsync(plan.ProductCount);
    Console.WriteLine($"  Id {firstProductId} .. {firstProductId + plan.ProductCount - 1}");
    Console.WriteLine();

    var result = await writer.WriteAsync(plan, mapper, targetState, userMap, firstProductId);

    await File.WriteAllTextAsync(statePath, JsonSerializer.Serialize(result.State, StateJson));

    Console.WriteLine();
    Console.WriteLine("TAMAM.");
    Console.WriteLine(
        $"  Tenant {target.TenantId} urun sayisi: {targetState.ProductCount} -> {targetState.ProductCount + result.State.ProductCount}"
    );
    Console.WriteLine($"  Geri alma durumu: {statePath}");
    Console.WriteLine();
    Console.WriteLine("Sonraki adimlar:");
    Console.WriteLine("  1. SuperAdmin ile onbellegi bosalt (backend restart GEREKMEZ, diger tenantlar etkilenmez):");
    Console.WriteLine($"       DELETE /api/CacheManagement/tags/t:{target.TenantId}:tenant-report");
    Console.WriteLine($"       DELETE /api/CacheManagement/tags/t:{target.TenantId}:sales-report");
    Console.WriteLine(
        $"  2. Geri almak icin: dotnet run --project tools/demo-data/CloneToTenant1 -- --target {target.Label} --undo"
    );

    return 0;
}

static async Task<int> UndoAsync(
    CloneTarget target,
    CloneWriter writer,
    string statePath,
    bool force
)
{
    if (!File.Exists(statePath))
        throw new InvalidOperationException($"Geri alinacak kosu yok ({statePath} bulunamadi).");

    var state =
        JsonSerializer.Deserialize<CloneState>(await File.ReadAllTextAsync(statePath), StateJson)
        ?? throw new InvalidOperationException($"{statePath} okunamadi.");

    Console.WriteLine();
    Console.WriteLine($"Hedef              : {target.Database} ({target.Label})");
    Console.WriteLine($"Geri alinacak kosu : {state.CompletedAtUtc}");
    Console.WriteLine($"Tenant             : {state.TenantId}");
    Console.WriteLine($"Urun Id araligi    : {state.FirstProductId} .. {state.LastProductId} ({state.ProductCount} satir)");
    Console.WriteLine($"Acilan magaza      : {(state.CreatedStoreId is { } id ? id.ToString() : "-")}");

    if (!Confirm($"Bu {state.ProductCount} urun {target.Database} uzerinden SILINECEK.", force))
        return 0;

    Console.WriteLine();
    await writer.UndoAsync(state);

    File.Delete(statePath);

    Console.WriteLine();
    Console.WriteLine("TAMAM — kosu geri alindi.");
    Console.WriteLine(
        $"Onbellegi de bosaltmayi unutma (t:{target.TenantId}:tenant-report, t:{target.TenantId}:sales-report)."
    );

    return 0;
}

static void PrintPlan(ClonePlan plan, TargetState target, TransformResult preview, int firstId)
{
    var sold = plan.SourceProducts.Count(p => p.SoldAt is not null);
    var active = plan.SourceProducts.Count(p => p is { State: 1, IsDeleted: false });
    var minSold = plan.SourceProducts.Where(p => p.SoldAt is not null).Min(p => p.SoldAt);
    var maxSold = plan.SourceProducts.Where(p => p.SoldAt is not null).Max(p => p.SoldAt);
    var sealedSales = preview.Rows.Count(r => r.SoldAt is not null && r.SoldFineValue is not null);

    Console.WriteLine($"Hedef tenant       : {target.TenantName}");
    Console.WriteLine($"Mevcut urun        : {target.ProductCount}");
    Console.WriteLine($"Eklenecek urun     : {plan.ProductCount}  (aktif {active}, satilmis {sold})");
    Console.WriteLine($"Has muhurlu satis  : {sealedSales} / {sold}");
    Console.WriteLine($"Satis araligi      : {minSold:yyyy-MM-dd} .. {maxSold:yyyy-MM-dd}");
    Console.WriteLine($"Yeni Id araligi    : {firstId} .. {firstId + plan.ProductCount - 1}");
    Console.WriteLine($"Diger tenant urunu : {target.OtherTenantProductCount}  (degismeyecek)");

    Console.WriteLine();
    Console.WriteLine("Magaza eslemesi:");
    foreach (var a in plan.StoreAssignments)
    {
        Console.WriteLine(
            $"  {a.Source.Id, 4} {a.Source.Name, -20} -> {a.TargetStoreId} {a.TargetStoreName, -24} ({a.ProductCount} urun)"
        );
    }

    Console.WriteLine();
    Console.WriteLine("Kullanici eslemesi (satis sayisina gore):");
    foreach (var m in plan.UserMappings)
    {
        Console.WriteLine(
            $"  {m.Source.FullName, -20} -> {m.Target.FullName, -20} (satis {m.SaleCount}, ekleyen {m.CreatedCount})"
        );
    }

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
