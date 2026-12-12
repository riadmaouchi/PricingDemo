using Concurrency.Scenarios;

namespace Concurrency.Tests;

public sealed class ConcurrencyScenariosTests
{
    [Fact]
    public void Venue_spot_book_never_loses_nor_repeats_a_tick_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(VenueSpotBookConcurrencyScenarios.VenueTicksRecordedWhilePublishingAreNeverLostNorPublishedTwice);

    [Fact]
    public void Topic_is_provisioned_exactly_once_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(TopicProvisioningConcurrencyScenarios.PublishersRacingToEnsureATopicProvisionItExactlyOnce);

    [Fact]
    public void A_failed_topic_provisioning_is_never_cached_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(TopicProvisioningConcurrencyScenarios.PublishersRacingAfterAFailedProvisioningProvisionItAgainUntilItSucceeds);

    [Fact]
    public void Option_chain_feed_is_shared_then_released_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(OptionChainFeedsConcurrencyScenarios.TradersJoiningAndLeavingShareOneUpstreamReleasedByTheLastOne);

    [Fact]
    public void Option_chain_feed_delivers_the_latest_board_without_going_back_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(OptionChainFeedsConcurrencyScenarios.TradersReadingWhileUpdatesArePublishedEndOnTheLatestAndNeverGoBack);

    [Fact]
    public void Quote_sources_reach_the_latest_assigned_feeds_without_missing_a_change_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(AssignedInstrumentFeedsConcurrencyScenarios.SourcesFollowingTheSharingLoopAlwaysReachTheLatestFeedsAndOnlyEverSeePublishedOnes);

    [Fact]
    public void An_edge_partner_sends_each_round_at_most_once_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(CoveredForwardingConcurrencyScenarios.APartnerCoveringCopiesWhileItWatchesTheLinkSendsEachRoundOnceAtMost);

    [Fact]
    public void Option_quote_book_never_loses_the_latest_ticker_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(OptionQuoteBookConcurrencyScenarios.TickersRecordedWhileChainsArePublishedAreNeverLost);

    [Fact]
    public void Option_quote_book_republishes_the_latest_restamp_for_liveness_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(OptionQuoteBookConcurrencyScenarios.RestampsRecordedWhilePublishingForLivenessAreRepublishedWithTheirLatestStamp);
}
