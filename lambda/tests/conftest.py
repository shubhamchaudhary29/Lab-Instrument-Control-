import os
import sys
from pathlib import Path

# Fake credentials, so a mistake in a test can never reach a real account.
os.environ["AWS_ACCESS_KEY_ID"] = "testing"
os.environ["AWS_SECRET_ACCESS_KEY"] = "testing"
os.environ["AWS_SESSION_TOKEN"] = "testing"
os.environ["AWS_DEFAULT_REGION"] = "us-east-1"
os.environ.pop("AWS_PROFILE", None)
os.environ.pop("ABSORBANCE_THRESHOLD", None)

sys.path.insert(0, str(Path(__file__).parents[1] / "src"))
