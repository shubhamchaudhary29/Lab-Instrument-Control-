"""Turns an uploaded plate reader run (JSON) into a CSV and a summary file.

runs/<name>.json  ->  processed/<runId>.csv + processed/<runId>.summary.json
bad file          ->  rejected/<name>.error.json
"""

import csv
import io
import json
import logging
import os
import re
import statistics
from datetime import datetime
from urllib.parse import unquote_plus

import boto3

logger = logging.getLogger()
logger.setLevel(logging.INFO)

s3 = boto3.client("s3")

MAX_BYTES = 256 * 1024  # a full 96-well run is about 8 KB
THRESHOLD = float(os.environ.get("ABSORBANCE_THRESHOLD", "1.0"))

UUID = re.compile(r"[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", re.IGNORECASE)
WELL = re.compile(r"[A-H]([1-9]|1[0-2])")
UTC_TIME = re.compile(
    r"[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?Z"
)


class BadRun(Exception):
    """The file itself is wrong, so trying again will not help."""


def lambda_handler(event, context):
    failed = []
    for record in event.get("Records", []):
        bucket = record["s3"]["bucket"]["name"]
        # S3 URL-encodes keys in events: "my run.json" arrives as "my+run.json".
        key = unquote_plus(record["s3"]["object"]["key"])
        try:
            process_file(bucket, key)
        except Exception:
            # An AWS error or a bug. Finish the other records before failing.
            logger.exception("Could not process %r", key)
            failed.append(key)

    if failed:
        # Raising makes Lambda retry the event (twice, see template.yaml).
        # Records that already worked are simply written again.
        raise RuntimeError(f"{len(failed)} file(s) could not be processed")


def process_file(bucket, key):
    # The S3 trigger already filters on this. Checking again means the function
    # can never loop on its own output, even if the trigger is changed later.
    if not (key.startswith("runs/") and key.endswith(".json")):
        logger.warning("Ignoring %r", key)
        return

    try:
        run = parse_run(read_object(bucket, key))
    except BadRun as error:
        logger.warning("Rejected %r: %s", key, error)
        write_json(bucket, rejected_key(key), {"sourceKey": key, "reason": str(error)})
        return

    # runId was checked to be a UUID, so it is safe to use in a key.
    # The summary is written last: if it exists, the CSV does too.
    output = f"processed/{run['runId']}"
    write_object(bucket, f"{output}.csv", to_csv(run), "text/csv; charset=utf-8")
    write_json(bucket, f"{output}.summary.json", summarise(run, key))
    logger.info("Processed %r into %s", key, output)


# ---------- S3 ----------

def read_object(bucket, key):
    body = s3.get_object(Bucket=bucket, Key=key)["Body"]
    data = body.read(MAX_BYTES + 1)  # never load a huge file into memory
    if len(data) > MAX_BYTES:
        raise BadRun(f"file is larger than {MAX_BYTES} bytes")
    return data


def write_object(bucket, key, text, content_type):
    s3.put_object(
        Bucket=bucket, Key=key, Body=text.encode("utf-8"), ContentType=content_type
    )


def write_json(bucket, key, value):
    write_object(bucket, key, json.dumps(value, indent=2), "application/json")


def rejected_key(key):
    """runs/day 1/a.json -> rejected/day_1_a.error.json"""
    name = key.removeprefix("runs/").removesuffix(".json")
    safe_name = re.sub(r"[^A-Za-z0-9_-]", "_", name)[:200]
    return f"rejected/{safe_name}.error.json"


# ---------- Validation ----------

def require(condition, message):
    if not condition:
        raise BadRun(message)


def parse_run(data):
    """Check every field and return a run with only the fields we know."""
    try:
        # utf-8-sig also accepts the byte order mark some Windows tools add.
        run = json.loads(data.decode("utf-8-sig"))
    except (ValueError, RecursionError):
        raise BadRun("file is not valid UTF-8 JSON") from None

    require(isinstance(run, dict), "file must contain a JSON object")
    version = run.get("schemaVersion")
    require(type(version) is int and version == 1, "schemaVersion must be 1")

    run_id = run.get("runId")
    require(isinstance(run_id, str) and UUID.fullmatch(run_id), "runId must be a UUID")

    # type(...) is int, not isinstance: in Python True also counts as an int.
    wavelength = run.get("wavelengthNm")
    require(
        type(wavelength) is int and 340 <= wavelength <= 750,
        "wavelengthNm must be a whole number from 340 to 750",
    )

    instrument = run.get("instrument")
    require(isinstance(instrument, dict), "instrument must be an object")

    started = check_time(run.get("startedAtUtc"), "startedAtUtc")
    finished = check_time(run.get("finishedAtUtc"), "finishedAtUtc")
    require(started <= finished, "finishedAtUtc is before startedAtUtc")

    return {
        "runId": run_id.lower(),
        "instrument": {
            name: check_text(instrument.get(name), f"instrument.{name}")
            for name in ("model", "firmware", "serial")
        },
        "operator": check_text(run.get("operator"), "operator"),
        "wavelengthNm": wavelength,
        "startedAtUtc": run["startedAtUtc"],
        "finishedAtUtc": run["finishedAtUtc"],
        "readings": check_readings(run.get("readings")),
    }


def check_readings(readings):
    require(isinstance(readings, list) and readings, "readings must be a non-empty list")

    checked = []
    seen = set()
    for number, reading in enumerate(readings):
        where = f"readings[{number}]"
        require(isinstance(reading, dict), f"{where} must be an object")

        well = reading.get("well")
        require(
            isinstance(well, str) and WELL.fullmatch(well),
            f"{where}.well must be A1 to H12",
        )
        require(well not in seen, f"well {well} appears more than once")
        seen.add(well)

        absorbance = reading.get("absorbance")
        require(
            type(absorbance) in (int, float) and 0 <= absorbance <= 4,
            f"{where}.absorbance must be a number from 0 to 4",
        )
        check_time(reading.get("readAtUtc"), f"{where}.readAtUtc")

        checked.append({
            "well": well,
            # Round once here so the CSV and the summary use the same numbers.
            # abs() turns -0.0 into 0.0.
            "absorbance": round(abs(float(absorbance)), 3),
            "readAtUtc": reading["readAtUtc"],
        })
    return checked


def check_time(value, name):
    require(
        isinstance(value, str) and UTC_TIME.fullmatch(value),
        f"{name} must look like 2026-12-30T06:00:00Z",
    )
    try:
        return datetime.fromisoformat(value)
    except ValueError:  # right shape but not a real date, such as month 13
        raise BadRun(f"{name} is not a real date and time") from None


def check_text(value, name):
    require(
        isinstance(value, str) and 1 <= len(value) <= 100 and value.isprintable(),
        f"{name} must be 1 to 100 printable characters",
    )
    return value


# ---------- Output ----------

def to_csv(run):
    """CSV as defined in docs/RUN_FORMAT.md.

    A cell starting with = + - or @ can run as a formula in Excel. None can here:
    every column was checked against a strict pattern or is a number of 0 or more.
    Free text (operator, instrument) must not be added without escaping it.
    """
    out = io.StringIO()
    writer = csv.writer(out, lineterminator="\n")
    writer.writerow(["runId", "well", "wavelengthNm", "absorbance", "readAtUtc"])
    for reading in run["readings"]:
        writer.writerow([
            run["runId"],
            reading["well"],
            run["wavelengthNm"],
            f"{reading['absorbance']:.3f}",
            reading["readAtUtc"],
        ])
    return out.getvalue()


def summarise(run, source_key):
    values = [reading["absorbance"] for reading in run["readings"]]
    return {
        "schemaVersion": 1,
        "runId": run["runId"],
        "sourceKey": source_key,
        "instrument": run["instrument"],
        "operator": run["operator"],
        "wavelengthNm": run["wavelengthNm"],
        "startedAtUtc": run["startedAtUtc"],
        "finishedAtUtc": run["finishedAtUtc"],
        "count": len(values),
        "mean": round(statistics.fmean(values), 4),
        "min": min(values),
        "max": max(values),
        "threshold": THRESHOLD,
        "wellsAboveThreshold": [
            reading["well"]
            for reading in run["readings"]
            if reading["absorbance"] > THRESHOLD
        ],
    }
