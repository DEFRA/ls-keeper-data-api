namespace KeeperData.Core.DTOs;

public sealed record HoldingDetail(
    string Identifier,
    string? HoldingType,
    string? Name,
    DateTimeOffset? StartDate,
    DateTimeOffset? EndDate,
    HoldingLocation Location,
    IReadOnlyList<HoldingAssociation> Associations,
    IReadOnlyList<string> AllowedSpecies,
    IReadOnlyList<HoldingMark> Marks);

public sealed record HoldingLocation(
    string? OsMapReference,
    int? Easting,
    int? Northing,
    HoldingAddress Address,
    HoldingAddress CorrespondenceAddress);

public sealed record HoldingAddress(
    long? Udprn,
    string? AddressLine1,
    string? AddressLine2,
    string? PostTown,
    string? Locality,
    string? Postcode,
    string? Country)
{
    public static HoldingAddress Empty { get; } = new(null, null, null, null, null, null, null);
}

/// <summary>
/// A party associated with the holding. SAM can list several emails, mobiles and telephones for a
/// party: Emails, Mobiles and Telephones hold every one in the order SAM lists them, and Email,
/// Mobile and Telephone hold the first of each.
/// </summary>
public sealed record HoldingAssociation(
    string CustomerNumber,
    string? Title,
    string? FirstName,
    string? LastName,
    string? Name,
    string PartyType,
    string? Email,
    string? Mobile,
    string? Telephone,
    IReadOnlyList<string> Emails,
    IReadOnlyList<string> Mobiles,
    IReadOnlyList<string> Telephones,
    PartyAddress Address,
    IReadOnlyList<HoldingRole> Roles);

public sealed record PartyAddress(
    string? AddressLine1,
    string? AddressLine2,
    string? AddressTown,
    string? AddressLocality,
    string? AddressNation,
    string? AddressPostcode,
    string? AddressCountryCode);

public sealed record HoldingRole(
    string Code,
    IReadOnlyList<string> Species);

public sealed record HoldingMark(
    string Mark,
    DateTimeOffset? StartDate,
    DateTimeOffset? EndDate,
    IReadOnlyList<string> Species);