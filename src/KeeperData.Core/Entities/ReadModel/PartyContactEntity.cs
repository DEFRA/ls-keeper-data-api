namespace KeeperData.Core.Entities.ReadModel;

/// <summary>
/// One contact value of a party in the normalised SAM read model. SAM lists several emails,
/// telephones and mobiles per party, so a party has a row for each, numbered in the order SAM lists
/// them. Emails are stored lower case.
/// </summary>
public class PartyContactEntity
{
    public const string EmailType = "email";
    public const string TelephoneType = "telephone";
    public const string MobileType = "mobile";

    public string PartyId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public int Ordinal { get; set; }
}