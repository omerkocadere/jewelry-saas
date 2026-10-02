using System.ServiceModel;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Invoicing;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>Live invoicing is a production server's switch alone: a test site that turns it on does not start.</summary>
public class InvoicingOptionsTests
{
    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "KuyumSmart";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    public void LiveInvoicing_OutsideProduction_StopsTheServer(string environment) =>
        Assert.True(
            new InvoicingEnvironmentValidator(new Environment(environment))
                .Validate(null, new InvoicingOptions { AllowLive = true })
                .Failed
        );

    [Fact]
    public void LiveInvoicing_InProduction_IsTheOwnersCall() =>
        Assert.True(
            new InvoicingEnvironmentValidator(new Environment("Production"))
                .Validate(null, new InvoicingOptions { AllowLive = true })
                .Succeeded
        );

    [Fact]
    public void NoLiveInvoicing_StartsAnywhere() =>
        Assert.True(
            new InvoicingEnvironmentValidator(new Environment("Development")).Validate(null, new InvoicingOptions()).Succeeded
        );

    [Fact]
    public void ALockedServer_OpensNoChannelToTheLiveService()
    {
        using var channels = new PayFlexChannels(Microsoft.Extensions.Options.Options.Create(new InvoicingOptions()));

        Assert.Throws<InvalidOperationException>(() => channels.Open(PayFlexEnvironment.Live));

        var test = (IClientChannel)channels.Open(PayFlexEnvironment.Test);
        test.Abort();
    }
}
