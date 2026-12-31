using Concurrency.Scenarios;

namespace Concurrency.Tests;

[Collection(SystematicConcurrencyTesting.OneExplorationAtATime)]
public sealed class ConcurrencyScenariosTests
{
    [Fact]
    public void Venue_spot_book_never_loses_nor_repeats_a_tick_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(VenueSpotBookConcurrencyScenarios.VenueTicksRecordedWhilePublishingAreNeverLostNorPublishedTwice);

    [Fact]
    public void Traded_volume_book_counts_each_recorded_trade_once_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(TradedVolumeBookConcurrencyScenarios.TradesRecordedWhileSecondsAreTakenAreEachCountedOnceOrRefused);

    [Fact]
    public void Topic_is_provisioned_exactly_once_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(TopicProvisioningConcurrencyScenarios.PublishersRacingToEnsureATopicProvisionItExactlyOnce);

    [Fact]
    public void A_failed_topic_provisioning_is_never_cached_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(TopicProvisioningConcurrencyScenarios.PublishersRacingAfterAFailedProvisioningProvisionItAgainUntilItSucceeds);

    [Fact]
    public void Publishers_share_one_broker_connection_and_its_replacement_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(SharedConnectionConcurrencyScenarios.PublishersShareOneConnectionAndOneReplacementOnceItIsLost);

    [Fact]
    public void A_failed_broker_connection_is_never_shared_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(SharedConnectionConcurrencyScenarios.AFailedConnectionIsNeverSharedWithTheNextPublishers);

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

    [Fact]
    public void Each_key_receives_its_latest_value_one_at_a_time_and_a_slow_key_never_delays_another_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(LatestValuePerKeyConcurrencyScenarios.EachKeyReceivesItsLatestValueOneAtATimeWhileASlowKeyNeverDelaysAnother);

    [Fact]
    public void A_failed_delivery_is_reported_and_the_next_value_of_the_key_still_arrives_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(LatestValuePerKeyConcurrencyScenarios.AFailedDeliveryIsReportedAndTheNextValueOfTheKeyStillArrives);

    [Fact]
    public void Actions_the_model_asks_for_at_once_respect_the_pause_of_a_request_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(AssistantActionsConcurrencyScenarios.ActionsAskedAtOnceOnOneRequestKeepOneProposal);

    [Fact]
    public void A_proposal_decided_by_several_replicas_at_once_runs_once_at_most_under_every_explored_interleaving() =>
        SystematicConcurrencyTesting.ExploreInterleavings(AssistantActionsConcurrencyScenarios.ReplicasDecidingAtOnceRunAProposalOnceAtMost);
}
