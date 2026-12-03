from platform_footprint import footprint, overspent


def test_footprint_averages_each_container_over_the_samples():
    samples = [
        {"gateway": (0.10, 150.0), "pricing-silo": (0.20, 210.0)},
        {"gateway": (0.30, 170.0)},
    ]

    assert footprint(samples) == {
        "gateway": {"cores": 0.2, "mebibytes": 160.0},
        "pricing-silo": {"cores": 0.2, "mebibytes": 210.0},
    }


def test_a_container_above_its_memory_or_cpu_ceiling_is_reported():
    budget = {"gateway": {"cores": 0.1, "mebibytes": 100.0}}

    assert overspent(budget, {"gateway": {"cores": 0.2, "mebibytes": 131.0}}) == []
    assert overspent(budget, {"gateway": {"cores": 0.21, "mebibytes": 131.1}}) == [
        "gateway: 131.1 MiB at rest, budget 100.0 MiB (ceiling 131.0)",
        "gateway: 0.21 core at rest, budget 0.1 core (ceiling 0.200)",
    ]


def test_new_and_missing_containers_are_reported():
    budget = {"gateway": {"cores": 0.1, "mebibytes": 100.0}}

    assert overspent(budget, {"web": {"cores": 0.0, "mebibytes": 8.0}}) == [
        "web: no footprint budget yet (8.0 MiB, 0.0 core); record it with --record",
        "gateway: budgeted but not running",
    ]
