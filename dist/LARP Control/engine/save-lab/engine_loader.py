"""Load only verified source modules from a Save Garage engine folder (by default the vendored copy)."""

import contextlib
import hashlib
import importlib
import importlib.abc
import importlib.util
import json
import os
import sys
from pathlib import Path
from types import SimpleNamespace

from lab_messages import LabError


ENGINE_VERSION = '1.54.0'
COMPLETION_MODULES = (
    'activities', 'activities2', 'collectibles2', 'compendium', 'discovery', 'fencing', 'gyms', 'hoops', 'robberies',
    'vehicles_compendium',
)
MAIN_MODULES = (
    'challenges', 'checklist', 'featurelib', 'growth', 'levels', 'money', 'outfits', 'player', 'savedit', 'statnames',
    'world',
    *COMPLETION_MODULES,
)
LOCK = Path(__file__).with_name('engine-sha256.json')
VENDORED_ENGINE = Path(__file__).resolve().parent / 'vendor' / 'save-garage'
ENGINE_ENV = 'SAVE_LAB_ENGINE'


def default_engine_dir():
    override = os.environ.get(ENGINE_ENV)
    return Path(override) if override else VENDORED_ENGINE


class VerifiedModules(importlib.abc.MetaPathFinder, importlib.abc.Loader):
    def __init__(self, sources):
        self.sources = sources

    def find_spec(self, fullname, path=None, target=None):
        if fullname in self.sources:
            source, _ = self.sources[fullname]
            return importlib.util.spec_from_file_location(fullname, source, loader=self)
        return None

    def create_module(self, spec):
        return None

    def exec_module(self, module):
        source, data = self.sources[module.__name__]
        exec(compile(data, str(source), 'exec', dont_inherit=True), module.__dict__)


@contextlib.contextmanager
def load_engine(checkout):
    directory = checkout.resolve() / 'engine'
    expected = json.loads(LOCK.read_text(encoding='utf-8'))
    sources = {}
    for name, digest in expected.items():
        source = directory / f'{name}.py'
        if not source.is_file():
            raise LabError('missing_engine_module', module=name, version=ENGINE_VERSION)
        with source.open('rb') as stream:
            data = stream.read(8 * 1024 * 1024 + 1).replace(b'\r\n', b'\n')
        if hashlib.sha256(data).hexdigest() != digest:
            raise LabError('engine_hash_mismatch', module=name, version=ENGINE_VERSION)
        if name in sys.modules:
            raise LabError('engine_module_loaded', module=name)
        sources[name] = (source, data)

    loader = VerifiedModules(sources)
    sys.meta_path.insert(0, loader)
    try:
        yield SimpleNamespace(**{name: importlib.import_module(name) for name in MAIN_MODULES})
    finally:
        sys.meta_path.remove(loader)
        for name in sources:
            if getattr(sys.modules.get(name), '__loader__', None) is loader:
                del sys.modules[name]
