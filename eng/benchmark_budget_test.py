import json

from benchmark_budget import measured_allocations, overspent


def report(directory, benchmarks):
    path = directory / "Pricing.Benchmarks.CompositeSpotBenchmarks-report-full-compressed.json"
    path.write_text(json.dumps({"Benchmarks": benchmarks}))


def test_allocations_are_read_per_benchmark_and_benchmarks_without_memory_are_ignored(tmp_path):
    report(tmp_path, [
        {"FullName": "CompositeSpot.Record", "Memory": {"BytesAllocatedPerOperation": 0}},
        {"FullName": "Revalue(StrikeCount: 500)", "Memory": {"BytesAllocatedPerOperation": 168283}},
        {"FullName": "WithoutMemoryDiagnoser"},
    ])

    assert measured_allocations(str(tmp_path)) == {"CompositeSpot.Record": 0.0, "Revalue(StrikeCount: 500)": 168283.0}


def test_a_benchmark_may_allocate_ten_percent_more_plus_a_little_slack():
    budget = {"Revalue": 1000.0, "Record": 0.0}

    assert overspent(budget, {"Revalue": 1164.0, "Record": 64.0}) == []
    assert overspent(budget, {"Revalue": 1165.0, "Record": 0.0}) == ["Revalue: allocates 1165 B/op, budget 1000 B/op (ceiling 1164)"]
    assert overspent(budget, {"Revalue": 1000.0, "Record": 65.0}) == ["Record: allocates 65 B/op, budget 0 B/op (ceiling 64)"]


def test_new_and_vanished_benchmarks_are_reported_so_the_budget_stays_complete():
    findings = overspent({"Gone": 10.0}, {"New": 20.0})

    assert findings == [
        "New: no allocation budget yet (20 B/op); record it with --record",
        "Gone: budgeted but not measured; remove it from the budget or run it",
    ]
