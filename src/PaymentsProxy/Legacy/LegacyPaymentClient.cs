using System.ServiceModel;
using Microsoft.Extensions.Options;

namespace PaymentsProxy.Legacy;

public interface ILegacyPaymentClient
{
    /// <exception cref="LegacyServiceException">The service could not be reached or did not give a usable reply.</exception>
    Task<LegacyCreateResult> CreateAsync(string customerRef, decimal amount, string currency, string description);

    /// <inheritdoc cref="CreateAsync"/>
    Task<LegacyStatusResult> GetStatusAsync(string orderCode);

    /// <inheritdoc cref="CreateAsync"/>
    Task<LegacyCancelResult> CancelAsync(string orderCode);
}

public enum LegacyFailure
{
    /// <summary>The call never got there, so nothing happened.</summary>
    Unreachable,

    /// <summary>No reply in time. The operation may have run.</summary>
    Timeout,

    /// <summary>The connection broke or the reply makes no sense. The operation may have run.</summary>
    BadReply,
}

public sealed class LegacyServiceException(LegacyFailure failure, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public LegacyFailure Failure { get; } = failure;
}

/// <summary>Calls the SOAP service and turns every way it can fail into a <see cref="LegacyServiceException"/>.</summary>
public sealed class LegacyPaymentClient : ILegacyPaymentClient, IDisposable
{
    private readonly ChannelFactory<ILegacyPaymentContract> _factory;

    public LegacyPaymentClient(IOptions<PaymentsProxyOptions> options)
    {
        var url = new Uri(options.Value.LegacySoapUrl);
        var timeout = options.Value.LegacyTimeout;
        var security = url.Scheme == Uri.UriSchemeHttps ? BasicHttpSecurityMode.Transport : BasicHttpSecurityMode.None;
        var binding = new BasicHttpBinding(security) { OpenTimeout = timeout, SendTimeout = timeout, CloseTimeout = timeout };
        _factory = new ChannelFactory<ILegacyPaymentContract>(binding, new EndpointAddress(url));
    }

    public Task<LegacyCreateResult> CreateAsync(string customerRef, decimal amount, string currency, string description) =>
        CallAsync(c => c.CreateAsync(customerRef, amount, currency, description));

    public Task<LegacyStatusResult> GetStatusAsync(string orderCode) => CallAsync(c => c.GetStatusAsync(orderCode));

    public Task<LegacyCancelResult> CancelAsync(string orderCode) => CallAsync(c => c.CancelAsync(orderCode));

    public void Dispose() => _factory.Abort();

    private async Task<T> CallAsync<T>(Func<ILegacyPaymentContract, Task<T>> call)
        where T : class, ILegacyResult
    {
        // The factory is expensive and shared. A channel is cheap, and a failed one cannot be used again,
        // so each call gets its own.
        var channel = _factory.CreateChannel();
        try
        {
            var result = await call(channel);
            return string.IsNullOrEmpty(result?.ResultCode)
                ? throw new LegacyServiceException(LegacyFailure.BadReply, "The legacy service replied without a result code.")
                : result;
        }
        catch (CommunicationException ex) when (NeverConnected(ex))
        {
            throw new LegacyServiceException(LegacyFailure.Unreachable, "The legacy service cannot be reached.", ex);
        }
        catch (TimeoutException ex)
        {
            throw new LegacyServiceException(LegacyFailure.Timeout, "The legacy service did not reply in time.", ex);
        }
        // A SOAP Fault, a cut connection, or a reply that is not the expected XML. The SOAP library throws many
        // types for the last one, even NullReferenceException for an empty reply.
        catch (Exception ex) when (ex is not LegacyServiceException)
        {
            throw new LegacyServiceException(LegacyFailure.BadReply, "The legacy service gave an invalid reply.", ex);
        }
        finally
        {
            // Calls over HTTP keep no session, so there is nothing to close in an orderly way.
            ((IClientChannel)channel).Abort();
        }
    }

    // The type alone is not enough: a refused connection comes as a plain CommunicationException.
    private static bool NeverConnected(CommunicationException exception) =>
        exception is EndpointNotFoundException
        || exception.InnerException is HttpRequestException
        {
            HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError
        };
}
