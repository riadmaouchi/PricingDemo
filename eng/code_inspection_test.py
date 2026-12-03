import json

from code_inspection import findings_by_rule, improvements, regressions


def sarif(tmp_path, results):
    path = tmp_path / "report.sarif"
    path.write_text(json.dumps({"runs": [{"results": results}]}), encoding="utf-8")
    return str(path)


def test_counts_warnings_and_errors_per_rule_and_ignores_suggestions(tmp_path):
    report = sarif(tmp_path, [
        {"ruleId": "UnusedVariable", "level": "warning"},
        {"ruleId": "UnusedVariable", "level": "warning"},
        {"ruleId": "ArrangeTypeModifiers", "level": "error"},
        {"ruleId": "MemberCanBePrivate.Global", "level": "note"},
    ])

    assert findings_by_rule(report) == {"ArrangeTypeModifiers": 1, "UnusedVariable": 2}


def test_a_rule_found_more_often_than_its_baseline_is_a_regression():
    assert regressions({"UnusedVariable": 1}, {"UnusedVariable": 2, "RedundantCast": 1}) == [
        "UnusedVariable: 2 finding(s), baseline 1",
        "RedundantCast: 1 finding(s), baseline 0",
    ]
    assert regressions({"UnusedVariable": 2}, {"UnusedVariable": 2}) == []


def test_a_rule_found_less_often_asks_to_lower_the_baseline():
    assert improvements({"UnusedVariable": 2, "RedundantCast": 1}, {"UnusedVariable": 1}) == [
        "UnusedVariable: 1 finding(s), baseline 2; record the lower baseline with --record",
        "RedundantCast: 0 finding(s), baseline 1; record the lower baseline with --record",
    ]
