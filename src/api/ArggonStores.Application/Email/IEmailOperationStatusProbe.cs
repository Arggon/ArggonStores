namespace ArggonStores.Application.Email;




public interface IEmailOperationStatusProbe
{
    Task<EmailSendResult> ProbeAsync(string operationId, CancellationToken cancellationToken = default);
}
