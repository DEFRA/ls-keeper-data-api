using KeeperData.Core.Documents;
using KeeperData.Core.Repositories;

namespace KeeperData.Application.Services.Delegations;

/// <summary>
/// Who can appoint people to a business, whether a person can be appointed, and the record of an
/// appointment that was refused (LKPR-392, US-KA-01).
/// </summary>
public sealed class AppointmentService(
    IDelegationsRepository delegations,
    IGenericRepository<AppointmentRejectionDocument> rejections,
    TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// The holdings an account administers for a business: those it is the CPH holder of, and those it is
    /// an active keeper administrator for. Delegates administer nothing.
    /// </summary>
    public async Task<HashSet<string>> HoldingsAdministeredAsync(
        UserAccountDocument? account,
        string businessId,
        CancellationToken cancellationToken)
    {
        var administered = account.CphNumbersHeldFor(businessId);

        if (account is null || account.Deleted)
            return administered;

        var appointments = await delegations.FindActiveAsync(
            account.Id, businessId, DelegationRoles.KeeperAdministrator, cancellationToken);

        administered.UnionWith(appointments.SelectMany(x => x.CphNumbers));

        return administered;
    }

    /// <summary>
    /// Why a person cannot be appointed to a business, or null if they can. An invitation which lapsed
    /// does not count: a new one replaces it.
    /// </summary>
    public async Task<string?> RejectionReasonAsync(
        UserAccountDocument appointer,
        string businessId,
        string email,
        CancellationToken cancellationToken)
    {
        if (string.Equals(appointer.Email, email, StringComparison.OrdinalIgnoreCase))
            return AppointmentRejectionReasons.Self;

        var live = await delegations.FindLiveAsync(businessId, email, cancellationToken);

        return live is not null && (live.Status != DelegationStatuses.Invited || live.InvitationExpiresDate > Now)
            ? AppointmentRejectionReasons.Existing
            : null;
    }

    /// <summary>
    /// Records a refused appointment in the audit trail (US-KA-01 AC4).
    /// </summary>
    public Task RecordRejectionAsync(
        UserAccountDocument appointer,
        Appointment appointment,
        string reason,
        CancellationToken cancellationToken) =>
        rejections.AddAsync(new AppointmentRejectionDocument
        {
            Id = Guid.NewGuid().ToString(),
            Date = Now,
            ActorAccountId = appointer.Id,
            ActorName = appointer.DisplayName ?? appointer.Email,
            RecipientName = appointment.Name,
            RecipientEmail = appointment.Email.ToLowerInvariant(),
            BusinessId = appointment.BusinessId,
            Role = appointment.Role,
            CphNumbers = [.. appointment.CphNumbers],
            Reason = reason
        }, cancellationToken);

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;
}

/// <summary>
/// The person someone is trying to appoint.
/// </summary>
public record Appointment(
    string BusinessId,
    string Name,
    string Email,
    string Role,
    IReadOnlyList<string> CphNumbers);