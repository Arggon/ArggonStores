namespace ArggonStores.Application.Email;

/// <summary>
/// Polls a prior provider operation without starting a new send (Architect M3 / Reviewer M1).
/// </summary>
public interface IEmailOperationStatusProbe
{
    Task<EmailSendResult> ProbeAsync(string operationId, CancellationToken cancellationToken = default);
}
