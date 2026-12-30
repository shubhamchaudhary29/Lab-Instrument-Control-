"""Saves plate runs exported by the app (JSON) in an Oracle database.

python load_run.py run1.json run2.json
"""

import json
import os
import sys
from datetime import datetime
from decimal import Decimal

import oracledb


def read_time(text):
    return datetime.strptime(text, "%Y-%m-%dT%H:%M:%SZ")


def load_run(connection, run):
    """Save one run. Loading the same run again replaces it."""
    run_id = run["runId"].lower()
    readings = [
        (run_id, r["well"], r["absorbance"], read_time(r["readAtUtc"]))
        for r in run["readings"]
    ]
    try:
        with connection.cursor() as cursor:
            # Values are always sent as :1, :2 ... and never pasted into the SQL,
            # so text in a file cannot change the command.
            # Deleting a run also deletes its readings (ON DELETE CASCADE).
            cursor.execute("DELETE FROM plate_runs WHERE run_id = :1", [run_id])
            cursor.execute(
                "INSERT INTO plate_runs VALUES (:1, :2, :3, :4, :5, :6)",
                [
                    run_id,
                    run["instrument"]["model"],
                    run["instrument"]["serial"],
                    run["operator"],
                    run["wavelengthNm"],
                    read_time(run["startedAtUtc"]),
                ],
            )
            # One call for all wells instead of 96 separate ones.
            cursor.executemany("INSERT INTO readings VALUES (:1, :2, :3, :4)", readings)
        connection.commit()
    except Exception:
        # All or nothing: a bad reading must not leave half a plate behind.
        connection.rollback()
        raise
    return len(readings)


def read_file(path):
    # Decimal keeps 0.532 exact.
    with open(path, encoding="utf-8-sig") as file:
        return json.load(file, parse_float=Decimal)


def connect():
    return oracledb.connect(
        user=os.environ["ORACLE_USER"],
        password=os.environ["ORACLE_PASSWORD"],
        dsn=os.environ["ORACLE_DSN"],
    )


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit("Usage: python load_run.py <run.json> ...")
    with connect() as connection:
        for path in sys.argv[1:]:
            print(f"{path}: saved {load_run(connection, read_file(path))} readings")
