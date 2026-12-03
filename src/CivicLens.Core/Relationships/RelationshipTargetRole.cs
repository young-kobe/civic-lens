using System.Text.Json.Serialization;

namespace CivicLens.Core.Relationships;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RelationshipTargetRole
{
    SpecificMotion,
    WholeBillPackage,
    Procedural,
    NoIndividualCast,
    BillEditionSponsorship
}
