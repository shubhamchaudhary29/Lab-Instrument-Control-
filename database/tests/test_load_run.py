"""These tests need a real Oracle database. See database/README.md."""

import copy
import sys
from decimal import Decimal
from pathlib import Path

import oracledb
import pytest

DATABASE = Path(__file__).parents[1]
sys.path.insert(0, str(DATABASE))

from load_run import connect, load_run, read_file  # noqa: E402

SAMPLE = DATABASE.parent / "lambda" / "samples" / "good-run.json"


@pytest.fixture
def connection():
    with connect() as connection:
        with connection.cursor() as cursor:
            cursor.execute("DROP TABLE IF EXISTS readings")
            cursor.execute("DROP TABLE IF EXISTS plate_runs")
            script = (DATABASE / "schema.sql").read_text()
            for statement in script.split(";"):
                if statement.strip():
                    cursor.execute(statement)
        yield connection


@pytest.fixture
def run():
    return read_file(SAMPLE)


def count(connection, table):
    with connection.cursor() as cursor:
        return cursor.execute(f"SELECT COUNT(*) FROM {table}").fetchone()[0]


def test_saves_every_reading_exactly(connection, run):
    assert load_run(connection, run) == len(run["readings"])

    with connection.cursor() as cursor:
        oracledb.defaults.fetch_decimals = True
        rows = cursor.execute("SELECT well, absorbance FROM readings").fetchall()
    assert dict(rows) == {r["well"]: Decimal(r["absorbance"]) for r in run["readings"]}


def test_loading_twice_does_not_duplicate(connection, run):
    load_run(connection, run)
    load_run(connection, run)

    assert count(connection, "plate_runs") == 1
    assert count(connection, "readings") == len(run["readings"])


@pytest.mark.parametrize(
    "field, value", [("well", "Z9"), ("absorbance", Decimal("4.5"))]
)
def test_a_bad_reading_keeps_the_old_run(connection, run, field, value):
    load_run(connection, run)
    bad = copy.deepcopy(run)
    bad["operator"] = "someone else"
    bad["readings"][-1][field] = value

    with pytest.raises(oracledb.IntegrityError):
        load_run(connection, bad)

    assert count(connection, "readings") == len(run["readings"])
    with connection.cursor() as cursor:
        cursor.execute("SELECT operator_name FROM plate_runs")
        assert cursor.fetchone()[0] == run["operator"]


def test_sql_in_a_file_is_stored_as_text(connection, run):
    run["operator"] = "x'); DROP TABLE readings; --"
    load_run(connection, run)

    assert count(connection, "readings") == len(run["readings"])
