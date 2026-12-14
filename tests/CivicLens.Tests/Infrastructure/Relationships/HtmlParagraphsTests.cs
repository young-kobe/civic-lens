using CivicLens.Infrastructure.Relationships;
using CivicLens.Tests.Fixtures.RetrievalParity;

namespace CivicLens.Tests.Infrastructure.Relationships;

public sealed class HtmlParagraphsTests
{
    public static TheoryData<int> Pages() => [.. Enumerable.Range(0, ParityFixture.Load().Pages.Count)];

    [Theory]
    [MemberData(nameof(Pages))]
    public void ThePagesYieldTheParagraphsThatThePythonBaselineReads(int index)
    {
        var page = ParityFixture.Load().Pages[index];

        Assert.Equal(page.Paragraphs, HtmlParagraphs.Read(page.Html));
    }
}
