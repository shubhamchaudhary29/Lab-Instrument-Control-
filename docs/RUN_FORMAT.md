# Run file format, version 1

JSON (UTF-8, camelCase, timestamps ISO 8601 UTC ending in Z):

```json
{"schemaVersion":1,"runId":"8c1f0b1e-3f0e-4a8e-9a53-0d6d3f0f2a11",
 "instrument":{"model":"PR-96","firmware":"1.0","serial":"SN0001"},
 "operator":"shubham","wavelengthNm":450,
 "startedAtUtc":"2026-12-30T06:00:00Z","finishedAtUtc":"2026-12-30T06:00:12Z",
 "readings":[{"well":"A1","absorbance":0.532,"readAtUtc":"2026-12-30T06:00:01Z"}]}
```

CSV: header `runId,well,wavelengthNm,absorbance,readAtUtc`, one row per reading, `.` as decimal point.
XML: root `<plateRun schemaVersion="1" runId="...">` with `<instrument model firmware serial/>`, `<operator>`, `<wavelengthNm>`, `<startedAtUtc>`, `<finishedAtUtc>`, `<readings><reading well absorbance readAtUtc/></readings>`.
Absorbance always has 3 decimals in CSV and XML. A well appears at most once in a run.

Rules: `runId` is a UUID. Wells are A1 to H12, absorbance is 0 to 4, and the wavelength is a whole number from 340 to 750. `readings` has at least one entry, so a cancelled run is not exported. If two files share a `runId`, the last one processed wins.
