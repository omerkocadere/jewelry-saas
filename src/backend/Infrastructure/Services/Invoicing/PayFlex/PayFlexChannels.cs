using System.ServiceModel;
using System.Xml;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex.Generated;

namespace KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;

/// <summary>One WCF channel factory per PayFlex environment, built once — a channel is cheap, a factory is not.</summary>
/// <remarks>
/// The addresses are the server's (<see cref="InvoicingOptions"/>), never a tenant's: a tenant picks test or live, not where
/// its password is sent. The message size is raised from WCF's 64 KB: a downloaded invoice comes back as base64 PDF.
/// </remarks>
internal sealed class PayFlexChannels(IOptions<InvoicingOptions> options) : IDisposable
{
    /// <summary>Room for an invoice PDF, base64, with its envelope.</summary>
    private const int MaxMessageBytes = 20 * 1024 * 1024;

    private readonly Lazy<ChannelFactory<IClientInterfaceService>> _test = new(() =>
        Create(options.Value.PayFlexTestUrl, options.Value.PayFlexTimeout)
    );

    private readonly Lazy<ChannelFactory<IClientInterfaceService>> _live = new(() =>
        Create(options.Value.PayFlexLiveUrl, options.Value.PayFlexTimeout)
    );

    /// <summary>A fresh channel to <paramref name="environment"/>. Close it after the call, or abort it after a failure.</summary>
    /// <exception cref="InvalidOperationException">Live, on a server that does not issue live invoices.</exception>
    public IClientInterfaceService Open(PayFlexEnvironment environment)
    {
        // The last line, where every call to the live service passes. Each caller refuses a locked live mode first, with
        // an answer the owner can read; one that forgot is a bug, and stops here rather than at a tenant's real account
        // — the test database is restored from production, live accounts and all.
        if (environment == PayFlexEnvironment.Live && !options.Value.AllowLive)
            throw new InvalidOperationException(
                "Live invoicing is not enabled on this server; nothing is sent to PayFlex's live service."
            );

        return (environment == PayFlexEnvironment.Live ? _live : _test).Value.CreateChannel();
    }

    public void Dispose()
    {
        foreach (var factory in new[] { _test, _live }.Where(f => f.IsValueCreated).Select(f => f.Value))
        {
            try
            {
                factory.Close();
            }
            catch (CommunicationException)
            {
                factory.Abort();
            }
        }
    }

    private static ChannelFactory<IClientInterfaceService> Create(string url, TimeSpan timeout)
    {
        var binding = new BasicHttpBinding(BasicHttpSecurityMode.Transport)
        {
            MaxReceivedMessageSize = MaxMessageBytes,
            MaxBufferSize = MaxMessageBytes,
            ReaderQuotas = new XmlDictionaryReaderQuotas
            {
                MaxStringContentLength = MaxMessageBytes,
                MaxArrayLength = MaxMessageBytes,
                MaxDepth = 64,
            },
            OpenTimeout = timeout,
            SendTimeout = timeout,
            ReceiveTimeout = timeout,
            CloseTimeout = TimeSpan.FromSeconds(10),
        };

        return new ChannelFactory<IClientInterfaceService>(binding, new EndpointAddress(url));
    }
}
