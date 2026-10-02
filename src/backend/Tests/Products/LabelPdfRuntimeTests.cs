using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Services.Label;
using KuyumSmart.Infrastructure.Services.Pdf;
using KuyumSmart.Infrastructure.Services.QRCode;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// QuestPDF loads its native libraries the first time its settings are touched. Registration used to
/// touch them at boot, so a deploy that arrived without <c>QuestPdfSkia.dll</c> took the whole API
/// down — POS included — over a label printer. The libraries are now loaded on first use, and these
/// lock that the PDF path still sets its own licence and that <c>/healthz</c> can say whether they
/// loaded.
/// </summary>
public class LabelPdfRuntimeTests
{
    private static ThermalLabelService Service() =>
        new(
            new QRCodeService(NullLogger<QRCodeService>.Instance),
            Options.Create(new LabelOptions { PublicBaseUrl = "https://kuyumsmart.example/" }),
            NullLogger<ThermalLabelService>.Instance
        );

    private static Product Product() =>
        new()
        {
            Id = 42,
            TenantId = 7,
            Code = "YZK-00001",
            ShortCode = "abc12",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = 12.5m,
            Category = new Category { MeasurementType = CategoryMeasurementType.Length },
            Tenant = new Tenant { Name = "Goldman" },
            Store = new Store { Name = "Kuyumcukent" },
        };

    /// <summary>
    /// Nothing at startup sets the licence any more, so producing a PDF has to do it. QuestPDF only
    /// validates the licence once per process, so this proves the service reaches a working PDF, not
    /// that the licence was absent beforehand.
    /// </summary>
    [Fact]
    public async Task LabelPdfIsProducedAndTheCommunityLicenceIsSetByTheLabelPath()
    {
        var result = await Service().GenerateLabelsAsync([Product()], ["abc12"]);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal("%PDF"u8.ToArray(), result.Value[..4]);
        Assert.Equal(LicenseType.Community, QuestPDF.Settings.License);
    }

    [Fact]
    public async Task HealthCheckIsHealthyWhenTheNativeLibrariesLoad()
    {
        var result = await new QuestPdfHealthCheck().CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }
}
