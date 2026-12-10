using CivicLens.Application.Relationships;

namespace CivicLens.Tests.Application.Relationships;

public sealed class RelationshipPilotRunContextTests
{
    [Fact]
    public void AValidPilotContextPassesValidation()
    {
        var valid = new RelationshipPilotRunContext(new string('a', 64), "bm25-v1", new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero));
        valid.Validate();
        new RelationshipPilotRunContext(null, null, null).Validate();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-hex")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void AnInvalidCandidateSetDigestIsRefused(string digest) =>
        Assert.Throws<ArgumentException>(() => new RelationshipPilotRunContext(digest, "bm25-v1", null).Validate());

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankOrOverlongRetrievalMethodVersionIsRefused(string method)
    {
        Assert.Throws<ArgumentException>(() => new RelationshipPilotRunContext(null, method, null).Validate());
        Assert.Throws<ArgumentException>(() => new RelationshipPilotRunContext(null, new string('v', 65), null).Validate());
    }
}
