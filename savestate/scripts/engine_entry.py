"""Frozen Python host for the local Save Lab and Save Garage adapters."""
import contextlib
import datetime
import json
import runpy
import time
import uuid
import zipfile
import sys
from pathlib import Path

import cryptography.hazmat.primitives.ciphers
import cryptography.hazmat.primitives.ciphers.algorithms
import cryptography.hazmat.primitives.ciphers.modes

source = Path(sys.argv[1]).resolve()
sys.path.insert(0, str(source))
runpy.run_path(str(source / "savestate_bridge.py"), run_name="__main__")
