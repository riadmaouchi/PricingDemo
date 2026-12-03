import argparse
import json
import math

MEBIBYTES_PER_GIBIBYTE = 1024


def per_unit(measured_total: float, fixed: float, units: int) -> float:
    return max(measured_total - fixed, 0.0) / units


def project(measurement: dict, instruments: int, listings_per_instrument: float, feeder_pairs: int) -> dict:
    feeder = measurement["feeder"]
    silo = measurement["silo"]
    listings = instruments * listings_per_instrument
    feeder_cores_per_listing = per_unit(feeder["cores_per_replica"], 0.0, measurement["listings"])
    feeder_mebibytes_per_listing = per_unit(feeder["mebibytes_per_replica"], feeder["fixed_mebibytes"], measurement["listings"])
    silo_cores_per_instrument = per_unit(silo["cores"], 0.0, measurement["instruments"])
    silo_mebibytes_per_instrument = per_unit(silo["mebibytes"], silo["fixed_mebibytes"], measurement["instruments"])
    listings_per_pair = listings / feeder_pairs
    return {
        "instruments": instruments,
        "listings": round(listings),
        "feeder_replicas": 2 * feeder_pairs,
        "cores_per_feeder": round(listings_per_pair * feeder_cores_per_listing, 2),
        "gibibytes_per_feeder": round((feeder["fixed_mebibytes"] + listings_per_pair * feeder_mebibytes_per_listing) / MEBIBYTES_PER_GIBIBYTE, 2),
        "silo_cores": round(instruments * silo_cores_per_instrument, 1),
        "silo_gibibytes": round((silo["fixed_mebibytes"] + instruments * silo_mebibytes_per_instrument) / MEBIBYTES_PER_GIBIBYTE, 1),
        "silos_at_4_cores": math.ceil(instruments * silo_cores_per_instrument / 4),
    }


def main() -> int:
    parser = argparse.ArgumentParser(description="Project feeder and silo resources from a measured platform")
    parser.add_argument("measurement_file")
    parser.add_argument("--instruments", type=int, nargs="+", default=[1_000, 10_000, 100_000, 1_200_000])
    parser.add_argument("--listings-per-instrument", type=float, default=1.0)
    parser.add_argument("--feeder-pairs", type=int, default=4)
    arguments = parser.parse_args()
    with open(arguments.measurement_file, encoding="utf-8") as file:
        measurement = json.load(file)
    for instruments in arguments.instruments:
        print(json.dumps(project(measurement, instruments, arguments.listings_per_instrument, arguments.feeder_pairs)))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
