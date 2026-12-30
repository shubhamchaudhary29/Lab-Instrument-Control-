# Run processor (AWS Lambda)

Upload a run file to `runs/` in the S3 bucket and this function checks it and writes clean output next to it.

| Input | Output |
|---|---|
| good `runs/plate1.json` | `processed/<runId>.csv` and `processed/<runId>.summary.json` |
| bad `runs/plate1.json` | `rejected/plate1.error.json` with the reason |

The input and the CSV follow [docs/RUN_FORMAT.md](../docs/RUN_FORMAT.md). The summary has the count, mean, min, max and the wells strictly above a threshold (1.0 unless you change it).

## How it works

All the code is in `src/app.py`.

1. S3 calls `lambda_handler` with one or more records. Keys arrive URL-encoded, so they are decoded first.
2. `read_object` reads at most 256 KB. A full plate is about 8 KB.
3. `parse_run` checks every field: version, UUID, wells A1 to H12 with no repeats, absorbance 0 to 4, wavelength 340 to 750, times in UTC.
4. `to_csv` and `summarise` build the output. Absorbance is rounded to 3 decimals once, before both, so they always agree.

Choices worth knowing:

- **Bad file or AWS problem?** A bad file will be bad next time too, so the function writes the reason and finishes normally. An AWS error might go away, so the function raises and Lambda retries, at most twice. After that the event is dropped and only the log shows it.
- **Running twice is safe.** S3 can send the same event more than once. Output names come from the run ID and there is no "processed at" time, so a second run writes the same files again.
- **It can't trigger itself.** The trigger only watches `runs/`, the code checks the prefix again, and the IAM role can't write to `runs/`.
- **Untrusted input.** The run ID must be a UUID before it goes into a file name, and rejected names have odd characters replaced with `_`. Excel can run a cell that starts with `=`, so the CSV only has columns with strictly checked values. The operator name is free text and goes only into the summary JSON. Escape it if you ever put it in a spreadsheet.
- **Least privilege.** The role can read `runs/*`, write `processed/*` and `rejected/*`, and write to its own log group. Nothing else.

Known limits:

- Two different files with the same `runId` overwrite each other. The last one wins, and `sourceKey` in the summary says which file it was.
- Two rejected names that differ only in replaced characters (`a b` and `a_b`) share one error file.
- If you fix a rejected file and upload it again, the old error file stays until you delete it.
- Files in `runs/` that don't end in `.json` are ignored.

## Run the tests

No AWS account needed. From this folder, with Python 3.13:

```sh
python -m venv .venv
source .venv/bin/activate        # Windows: .venv\Scripts\activate
pip install -r requirements-dev.txt
python -m pytest
cfn-lint template.yaml
```

## Deploy

You need an AWS account, the AWS CLI signed in, and the [SAM CLI](https://docs.aws.amazon.com/serverless-application-model/latest/developerguide/install-sam-cli.html). AWS may charge for this, though a few test files should cost very little. Setting a budget alert first is a good idea.

```sh
sam build
sam deploy --guided --stack-name lab-runs --capabilities CAPABILITY_IAM
```

It asks for a `BucketName`, which must be unique across all of AWS. Then try it:

```sh
aws s3 cp samples/good-run.json s3://YOUR-BUCKET/runs/
aws s3 cp samples/bad-duplicate-well.json s3://YOUR-BUCKET/runs/
aws s3 ls s3://YOUR-BUCKET --recursive
aws logs tail LOG-GROUP-NAME      # the name is in the deploy output
```

## Delete it

AWS won't delete a bucket that still has files. **The first command permanently deletes every file in the bucket**, so check the name.

```sh
aws s3 rm s3://YOUR-BUCKET --recursive
sam delete --stack-name lab-runs
```

`sam deploy --guided` also creates a shared stack called `aws-sam-cli-managed-default` for uploads. Leave it if you use SAM for anything else.

## What was tested

Tested: the handler with pytest against moto, a fake S3 that runs in memory, the template with cfn-lint, and `sam build` on a local machine.

Not tested: **this has never been deployed to real AWS.** That means the real S3 trigger, the IAM permissions and Lambda's retries have not been tried. moto does not check IAM here, so a missing permission would only show up after deploying.
