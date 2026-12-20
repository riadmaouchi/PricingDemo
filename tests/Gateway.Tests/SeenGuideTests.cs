using System.Security.Claims;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.Tests;

public sealed class SeenGuideTests
{
    private sealed class SeenGuideBookForTests : ISeenGuideBook
    {
        public Dictionary<string, SortedSet<string>> Seen { get; } = [];

        public Task<string[]> ReadAsync(string user) => Task.FromResult(Seen.TryGetValue(user, out var guides) ? guides.ToArray() : []);

        public Task MarkSeenAsync(string user, string guide)
        {
            if (!Seen.TryGetValue(user, out var guides))
            {
                guides = new SortedSet<string>(StringComparer.Ordinal);
                Seen[user] = guides;
            }

            guides.Add(guide);
            return Task.CompletedTask;
        }
    }

    private static DefaultHttpContext SignedInAs(string? subject) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(subject is null ? [] : [new Claim("sub", subject)], "cookie")) };

    [Fact]
    public async Task A_user_marks_a_guide_seen_under_their_own_identity_once_whatever_the_number_of_marks()
    {
        var book = new SeenGuideBookForTests();

        (await SeenGuideEndpoints.ReadAsync(SignedInAs("client-1"), book)).ShouldBeOfType<Ok<string[]>>().Value.ShouldBeEmpty();
        (await SeenGuideEndpoints.MarkSeenAsync(SignedInAs("client-1"), book, new SeenGuide(SeenGuides.ClientFirstVisit))).ShouldBeOfType<NoContent>();
        (await SeenGuideEndpoints.MarkSeenAsync(SignedInAs("client-1"), book, new SeenGuide(SeenGuides.ClientFirstVisit))).ShouldBeOfType<NoContent>();

        (await SeenGuideEndpoints.ReadAsync(SignedInAs("client-1"), book)).ShouldBeOfType<Ok<string[]>>().Value.ShouldBe([SeenGuides.ClientFirstVisit]);
        (await SeenGuideEndpoints.ReadAsync(SignedInAs("client-2"), book)).ShouldBeOfType<Ok<string[]>>().Value.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("anything")]
    [InlineData("CLIENT-FIRST-VISIT")]
    public async Task Only_a_known_guide_is_kept(string? guide)
    {
        var book = new SeenGuideBookForTests();

        (await SeenGuideEndpoints.MarkSeenAsync(SignedInAs("client-1"), book, new SeenGuide(guide))).ShouldBeOfType<BadRequest<string>>();
        (await SeenGuideEndpoints.MarkSeenAsync(SignedInAs("client-1"), book, null)).ShouldBeOfType<BadRequest<string>>();
        book.Seen.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_session_without_a_subject_neither_reads_nor_marks()
    {
        var book = new SeenGuideBookForTests();

        (await SeenGuideEndpoints.ReadAsync(SignedInAs(null), book)).ShouldBeOfType<UnauthorizedHttpResult>();
        (await SeenGuideEndpoints.MarkSeenAsync(SignedInAs(null), book, new SeenGuide(SeenGuides.ClientFirstVisit))).ShouldBeOfType<UnauthorizedHttpResult>();
        book.Seen.ShouldBeEmpty();
        SeenGuides.KeyOf("ada").ShouldBe("desk:seen-guides:ada");
    }
}
