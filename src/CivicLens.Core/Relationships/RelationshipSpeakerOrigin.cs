using System.Text.Json.Serialization;

namespace CivicLens.Core.Relationships;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RelationshipSpeakerOrigin
{
    MemberOwnWords,
    OfficeNarrative,
    QuotedThirdParty
}
