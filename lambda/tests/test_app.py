import copy
import json
from pathlib import Path
from urllib.parse import quote_plus

import boto3
import pytest
from botocore.exceptions import ClientError
from moto import mock_aws

import app

SAMPLES = Path(__file__).parents[1] / "samples"
GOOD = json.loads((SAMPLES / "good-run.json").read_text())
RUN_ID = GOOD["runId"]
BUCKET = "test-runs"


@pytest.fixture
def s3(monkeypatch):
    with mock_aws():
        client = boto3.client("s3")
        client.create_bucket(Bucket=BUCKET)
        monkeypatch.setattr(app, "s3", client)
        yield client


def upload(s3, key, content):
    if not isinstance(content, bytes):
        content = json.dumps(content).encode()
    s3.put_object(Bucket=BUCKET, Key=key, Body=content)


def invoke(*keys):
    """Call the handler with the same shape of event that S3 sends."""
    app.lambda_handler({"Records": [
        {"s3": {"bucket": {"name": BUCKET}, "object": {"key": quote_plus(key, safe="/")}}}
        for key in keys
    ]}, None)


def files(s3):
    """Everything the function wrote, as {key: text}."""
    objects = s3.list_objects_v2(Bucket=BUCKET).get("Contents", [])
    return {
        o["Key"]: s3.get_object(Bucket=BUCKET, Key=o["Key"])["Body"].read().decode()
        for o in objects if not o["Key"].startswith("runs/")
    }


def changed(**fields):
    return {**copy.deepcopy(GOOD), **fields}


def changed_reading(**fields):
    run = copy.deepcopy(GOOD)
    run["readings"][0].update(fields)
    return run


def test_good_run_writes_csv_and_summary(s3):
    upload(s3, "runs/good.json", GOOD)
    invoke("runs/good.json")

    written = files(s3)
    assert set(written) == {f"processed/{RUN_ID}.csv", f"processed/{RUN_ID}.summary.json"}
    assert written[f"processed/{RUN_ID}.csv"] == (
        "runId,well,wavelengthNm,absorbance,readAtUtc\n"
        f"{RUN_ID},A1,450,0.532,2026-12-30T06:00:01Z\n"
        f"{RUN_ID},A2,450,1.250,2026-12-30T06:00:02Z\n"
        f"{RUN_ID},H12,450,2.000,2026-12-30T06:00:03Z\n"
    )
    summary = json.loads(written[f"processed/{RUN_ID}.summary.json"])
    assert summary["count"] == 3
    assert summary["mean"] == 1.2607
    assert summary["min"] == 0.532
    assert summary["max"] == 2.0
    assert summary["wellsAboveThreshold"] == ["A2", "H12"]
    assert summary["sourceKey"] == "runs/good.json"


def test_same_file_twice_gives_same_output(s3):
    upload(s3, "runs/good.json", GOOD)
    invoke("runs/good.json")
    first = files(s3)
    invoke("runs/good.json")
    assert files(s3) == first


BAD_RUNS = {
    "not an object": ([], "JSON object"),
    "wrong version": (changed(schemaVersion=2), "schemaVersion"),
    "version is true": (changed(schemaVersion=True), "schemaVersion"),
    "path in runId": (changed(runId="../../runs/x"), "runId"),
    "newline after runId": (changed(runId=RUN_ID + "\n"), "runId"),
    "wavelength low": (changed(wavelengthNm=339), "wavelengthNm"),
    "wavelength high": (changed(wavelengthNm=751), "wavelengthNm"),
    "wavelength text": (changed(wavelengthNm="450"), "wavelengthNm"),
    "no instrument": (changed(instrument=None), "instrument"),
    "no serial": (changed(instrument={"model": "PR-96", "firmware": "1.0"}), "serial"),
    "no operator": (changed(operator=""), "operator"),
    "not UTC": (changed(startedAtUtc="2026-12-30T06:00:00+05:30"), "startedAtUtc"),
    "month 13": (changed(startedAtUtc="2026-13-30T06:00:00Z"), "real date"),
    "ends before start": (changed(finishedAtUtc="2026-12-30T05:00:00Z"), "before"),
    "readings missing": (changed(readings=None), "readings"),
    "readings empty": (changed(readings=[]), "readings"),
    "reading not object": (changed(readings=["A1"]), "readings[0]"),
    "well I1": (changed_reading(well="I1"), "A1 to H12"),
    "well A13": (changed_reading(well="A13"), "A1 to H12"),
    "well A01": (changed_reading(well="A01"), "A1 to H12"),
    "duplicate well": (changed_reading(well="A2"), "more than once"),
    "absorbance negative": (changed_reading(absorbance=-0.001), "absorbance"),
    "absorbance high": (changed_reading(absorbance=4.001), "absorbance"),
    "absorbance NaN": (changed_reading(absorbance=float("nan")), "absorbance"),
    "absorbance true": (changed_reading(absorbance=True), "absorbance"),
    "formula in time": (changed_reading(readAtUtc="=1+1"), "readAtUtc"),
}


@pytest.mark.parametrize("run, reason", BAD_RUNS.values(), ids=BAD_RUNS.keys())
def test_bad_run_is_rejected_with_reason(s3, run, reason):
    upload(s3, "runs/bad.json", run)
    invoke("runs/bad.json")  # must not raise, or Lambda would retry

    written = files(s3)
    assert set(written) == {"rejected/bad.error.json"}
    assert reason in json.loads(written["rejected/bad.error.json"])["reason"]


@pytest.mark.parametrize("content, reason", [
    (b"", "JSON"),
    (b"{not json", "JSON"),
    (b"\xff\xfe\x00", "JSON"),
    (b"[" * 200_000, "JSON"),
    (b" " * (app.MAX_BYTES + 1), "larger"),
], ids=["empty", "broken", "not UTF-8", "deeply nested", "too big"])
def test_unreadable_file_is_rejected(s3, content, reason):
    upload(s3, "runs/bad.json", content)
    invoke("runs/bad.json")
    assert reason in json.loads(files(s3)["rejected/bad.error.json"])["reason"]


def test_limits_are_inclusive(s3):
    run = changed_reading(absorbance=0)
    run["readings"][1]["absorbance"] = 4
    upload(s3, "runs/limits.json", run)
    invoke("runs/limits.json")
    csv_text = files(s3)[f"processed/{RUN_ID}.csv"]
    assert ",0.000," in csv_text and ",4.000," in csv_text


def test_byte_order_mark_is_accepted(s3):
    upload(s3, "runs/bom.json", b"\xef\xbb\xbf" + json.dumps(GOOD).encode())
    invoke("runs/bom.json")
    assert f"processed/{RUN_ID}.csv" in files(s3)


def test_url_encoded_key(s3):
    key = "runs/day 1/plate+é.json"
    upload(s3, key, GOOD)
    invoke(key)
    assert json.loads(files(s3)[f"processed/{RUN_ID}.summary.json"])["sourceKey"] == key


def test_rejected_name_is_made_safe(s3):
    upload(s3, "runs/../a b/=x.json", b"bad")
    invoke("runs/../a b/=x.json")
    assert set(files(s3)) == {"rejected/___a_b__x.error.json"}


def test_formula_text_never_reaches_csv(s3):
    upload(s3, "runs/f.json", changed(operator="=HYPERLINK(1)"))
    invoke("runs/f.json")
    csv_text = files(s3)[f"processed/{RUN_ID}.csv"]
    assert "HYPERLINK" not in csv_text
    assert not any(cell[0] in "=+-@" for line in csv_text.splitlines() for cell in line.split(","))


def test_own_output_is_ignored(s3):
    upload(s3, "processed/x.summary.json", GOOD)
    upload(s3, "rejected/x.error.json", b"bad")
    before = files(s3)
    invoke("processed/x.summary.json", "rejected/x.error.json")
    assert files(s3) == before


def test_several_records_are_independent(s3):
    other_id = "11111111-2222-4333-8444-555555555555"
    upload(s3, "runs/bad.json", b"bad")
    upload(s3, "runs/one.json", GOOD)
    upload(s3, "runs/two.json", changed(runId=other_id))

    # The missing file is an AWS error, so the event must fail and be retried,
    # but only after the other records were handled.
    with pytest.raises(RuntimeError):
        invoke("runs/missing.json", "runs/bad.json", "runs/one.json", "runs/two.json")

    written = files(s3)
    assert "rejected/bad.error.json" in written
    assert "rejected/missing.error.json" not in written
    assert f"processed/{RUN_ID}.csv" in written
    assert f"processed/{other_id}.csv" in written


def test_failed_write_raises_so_lambda_retries(s3, monkeypatch):
    upload(s3, "runs/good.json", GOOD)

    def broken(**kwargs):
        raise ClientError({"Error": {"Code": "SlowDown"}}, "PutObject")

    monkeypatch.setattr(app.s3, "put_object", broken)
    with pytest.raises(RuntimeError):
        invoke("runs/good.json")


@pytest.mark.parametrize("path", sorted(SAMPLES.glob("*.json")), ids=lambda p: p.name)
def test_samples_do_what_their_names_say(path):
    if path.name.startswith("bad-"):
        with pytest.raises(app.BadRun):
            app.parse_run(path.read_bytes())
    else:
        app.parse_run(path.read_bytes())
