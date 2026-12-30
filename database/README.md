# Oracle database

`load_run.py` saves the JSON files exported by the app in two Oracle tables: one row per plate in `plate_runs` and one row per well in `readings`.

- Loading the same run again replaces it, so running the script twice does no harm.
- The database checks the wells, absorbance and wavelength itself. If one reading is bad, nothing from that file is saved.

## Try it

You need Docker and Python.

```
docker run -d --name plates-db -p 1521:1521 -e ORACLE_PASSWORD=test-only -e APP_USER=plates -e APP_USER_PASSWORD=test-only gvenzl/oracle-free:23-slim-faststart
pip install -r database/requirements-dev.txt
```

Set `ORACLE_USER=plates`, `ORACLE_PASSWORD=test-only` and `ORACLE_DSN=localhost:1521/FREEPDB1`. Wait about a minute for the database to start, then run the tests. They create the tables, and they delete what is in them each time.

```
python -m pytest database
python database/load_run.py lambda/samples/good-run.json
```

## Tested

The tests run on GitHub Actions against a real Oracle Database 23 in Docker. The script has not been used with a company database.
