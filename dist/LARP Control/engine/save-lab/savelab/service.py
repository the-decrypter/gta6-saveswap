"""The Save Lab editor as a JSON-RPC 2.0 service over stdio, for the desktop app.

One request per line on stdin, one response per line on stdout (UTF-8 JSON). stdout carries nothing else: anything
printed while a request runs goes to stderr. The desktop shell starts it with its bundled Python, isolated from the
user's environment (``-I``); ``-I`` implies ``-P``, so BOOTSTRAP puts the app root on ``sys.path`` itself:

    [python, '-I', '-c', BOOTSTRAP, <app root>]

In development, ``python3 -m savelab.service`` from the repository root works too.

Methods (params are a JSON object):
    hello()                                   -> {version, engine, languages}
    setLanguage({lang: 'en' | 'es'})          -> {lang}
    open({path})                              -> {name, sha256, bytes}; path is absolute; the save stays in memory
    inspect({listCheats?})                    -> the core.inspect report (money, completion, stats.total included;
                                                 an unreadable section is {available: false, reason, detail})
    preview({plan})                           -> {completionAfter: float | null, changes: [{label, from, to}]}
    save({plan, output})                      -> {output, sha256, log}; output is absolute; writes a new file, never
                                                 an existing one
    stats({query?, offset?, limit?})          -> {total, rows: [{key, label, owner, type, value}]}

Errors: a LabError is {code: -32000, message: <in the current language>, data: {key: message_id, values}};
unknown method -32601, bad params -32602, invalid request -32600, a line that isn't JSON -32700, and anything
unexpected -32603 (the service keeps running).
"""

import contextlib
import hashlib
import json
import math
import os
import struct
import sys
import traceback
from pathlib import Path

from engine_loader import ENGINE_VERSION, default_engine_dir, load_engine
from savelab import __version__, changes, completion, core, stats
from savelab.errors import LabError
from savelab.i18n import translate


# The desktop shell copies this string: [python, '-I', '-c', BOOTSTRAP, <app root>].
BOOTSTRAP = ("import sys, runpy; sys.path.insert(0, sys.argv[1]); "
             "runpy.run_module('savelab.service', run_name='__main__', alter_sys=True)")

LANGUAGES = ('en', 'es')
DEFAULT_LANGUAGE = 'en'

PARSE_ERROR = -32700
INVALID_REQUEST = -32600
METHOD_NOT_FOUND = -32601
INVALID_PARAMS = -32602
INTERNAL_ERROR = -32603
LAB_ERROR = -32000

# Core messages that name CLI options or commands, and the plan wording service callers see instead. data.key keeps
# the core's message id.
PLAN_WORDING = {
    'before_ending_requires_cheats': 'plan_before_ending_requires_cheats',
    'cheat_count': 'plan_cheat_count',
    'unknown_cheat': 'plan_unknown_cheat',
    'unknown_money': 'plan_unknown_money',
}
# What an engine reader can raise outside call_engine on a save it can't read (as core.isolated catches).
UNREADABLE = (LabError, LookupError, TypeError, ValueError)
# What reading a file that isn't a story save can raise before core.open_story names the problem (bad JSON or UTF-8
# after a JSAV header, a truncated section table).
NOT_A_STORY = (LookupError, TypeError, ValueError, struct.error, RecursionError)


class BadParams(Exception):
    pass


class UnknownMethod(Exception):
    pass


def is_path(value):
    """A whole path, as the desktop's dialogs give it: absolute on this OS (a relative one would land in whatever
    folder the service happens to run in)."""
    return isinstance(value, str) and value != '' and '\0' not in value and os.path.isabs(value)


def is_text(value):
    return isinstance(value, str)


def is_bool(value):
    return type(value) is bool


def is_int(value):
    return type(value) is int


def is_language(value):
    return value in LANGUAGES


def is_anything(value):
    return True


def take(params, schema):
    """params, checked against {name: (check, required)}: an object with no unknown names and every value valid."""
    params = {} if params is None else params
    if not isinstance(params, dict):
        raise BadParams('params must be an object')
    for name in params:
        if name not in schema:
            raise BadParams(f'unknown parameter {name}')
    for name, (check, required) in schema.items():
        if name not in params:
            if required:
                raise BadParams(f'missing {name}')
        elif not check(params[name]):
            raise BadParams(f'invalid {name}')
    return params


def json_safe(value):
    """value as strict JSON can carry it: lists and objects item by item, a non-finite float or any other object as
    text."""
    if isinstance(value, dict):
        return {str(key): json_safe(item) for key, item in value.items()}
    if isinstance(value, (list, tuple)):
        return [json_safe(item) for item in value]
    if isinstance(value, float) and not math.isfinite(value):
        return str(value)
    return value if value is None or isinstance(value, (str, int, float, bool)) else str(value)


def one_line(error):
    """An exception's type and message on one line, for stderr and internal-error replies."""
    return ' '.join(f'{type(error).__name__}: {error}'.split())


def log_cause(method, error):
    """Print to stderr the exception a method answers with a friendlier message id: the one that caused it, when there
    is one (the engine's own exception behind engine_process)."""
    print(f'{method}: {one_line(error.__cause__ or error)}', file=sys.stderr)


def same_path(a, b):
    return os.path.normcase(os.path.abspath(a)) == os.path.normcase(os.path.abspath(b))


class Service:
    """The editor's state (language, open save, loaded engine) and its methods. engine_factory is called once, on
    the first method that needs the engine."""

    def __init__(self, engine_factory):
        self._engine_factory = engine_factory
        self._engine = None
        self.language = DEFAULT_LANGUAGE
        self.story = None
        self.methods = {'hello': self.hello, 'setLanguage': self.set_language, 'open': self.open,
                        'inspect': self.inspect, 'preview': self.preview, 'save': self.save, 'stats': self.stats}

    def engine(self):
        if self._engine is None:
            self._engine = self._engine_factory()
        return self._engine

    def require_story(self):
        if self.story is None:
            raise LabError('no_save_open')
        return self.story

    # Methods.

    def hello(self, params):
        take(params, {})
        return {'version': __version__, 'engine': ENGINE_VERSION, 'languages': list(LANGUAGES)}

    def set_language(self, params):
        self.language = take(params, {'lang': (is_language, True)})['lang']
        return {'lang': self.language}

    def open(self, params):
        text = take(params, {'path': (is_path, True)})['path']
        self.story = None
        path = Path(text)
        engine = self.engine()
        try:
            story = core.open_story(path, engine)
        except LabError:
            raise
        except OSError as error:
            raise LabError('input_unreadable') from error
        except NOT_A_STORY as error:
            log_cause('open', error)
            raise LabError('jsav_required') from error
        self.story = story
        return {'name': path.name, 'sha256': story.sha256, 'bytes': len(story.data)}

    def inspect(self, params):
        list_cheats = take(params, {'listCheats': (is_bool, False)}).get('listCheats', False)
        story = self.require_story()
        return core.inspect(story, self.engine(), list_cheats)

    def preview(self, params):
        plan = take(params, {'plan': (is_anything, True)})['plan']
        story = self.require_story()
        engine = self.engine()
        result, log = core.apply(story, plan, engine)
        return {'completionAfter': self.completion_after(result, engine),
                'changes': changes.describe(story.data, result, plan, log, engine, self.language)}

    def save(self, params):
        params = take(params, {'plan': (is_anything, True), 'output': (is_path, True)})
        output = params['output']
        story = self.require_story()
        destination = Path(output)
        try:
            taken = destination.exists() or destination.is_symlink() or same_path(destination, story.path)
        except OSError as error:
            raise LabError('output_folder') from error
        if taken:
            raise LabError('output_exists')
        result, log = core.apply(story, params['plan'], self.engine())
        try:
            core.write_new_file(destination, result)
        except OSError as error:
            raise LabError('output_folder') from error
        return {'output': output, 'sha256': hashlib.sha256(result).hexdigest(), 'log': json_safe(log)}

    def stats(self, params):
        params = take(params, {'query': (is_text, False), 'offset': (is_int, False), 'limit': (is_int, False)})
        query = params.get('query', '')
        offset, limit = params.get('offset', 0), params.get('limit', stats.DEFAULT_LIMIT)
        stats.check_page(query, offset, limit)
        story = self.require_story()
        try:
            return stats.list_stats(story.data, self.engine(), query, offset, limit)
        except UNREADABLE as error:
            log_cause('stats', error)
            raise LabError(core.SECTION_UNAVAILABLE) from error

    def completion_after(self, data, engine):
        try:
            return completion.figure(data, engine)
        except UNREADABLE:
            return None

    # Protocol.

    def failure(self, request_id, code, message_id, **values):
        message = translate(self.language, message_id, **values)
        return {'jsonrpc': '2.0', 'id': request_id, 'error': {'code': code, 'message': message}}

    def internal_failure(self, request_id, error):
        """The -32603 reply for an unexpected exception. If even the translated message can't be built, the reply is
        put together from fixed English text, so it can't fail again."""
        detail = one_line(error)
        try:
            return self.failure(request_id, INTERNAL_ERROR, 'internal_error', error=detail)
        except Exception:  # noqa: BLE001 - the reply that reports a failure must not fail
            traceback.print_exc(file=sys.stderr)
            return {'jsonrpc': '2.0', 'id': request_id,
                    'error': {'code': INTERNAL_ERROR, 'message': f'Internal service error: {detail}'}}

    def lab_failure(self, request_id, error):
        response = self.failure(request_id, LAB_ERROR, PLAN_WORDING.get(error.message_id, error.message_id),
                                **error.values)
        response['error']['data'] = {'key': error.message_id,
                                     'values': {key: json_safe(value) for key, value in error.values.items()}}
        return response

    def call(self, request_id, method, params):
        try:
            if method not in self.methods:
                raise UnknownMethod
            return {'jsonrpc': '2.0', 'id': request_id, 'result': self.methods[method](params)}
        except UnknownMethod:
            return self.failure(request_id, METHOD_NOT_FOUND, 'unknown_method', method=method)
        except BadParams as error:
            return self.failure(request_id, INVALID_PARAMS, 'bad_params', method=method, detail=error)
        except LabError as error:
            return self.lab_failure(request_id, error)

    def dispatch(self, request_id, method, params):
        """The response to one method call. Anything unexpected, in the method or while building its error reply,
        becomes -32603 and the service keeps serving."""
        try:
            return self.call(request_id, method, params)
        except Exception as error:  # noqa: BLE001 - the service outlives any one failed request
            traceback.print_exc(file=sys.stderr)
            return self.internal_failure(request_id, error)

    def check_request(self, request):
        """handle without its guard: -32600 for a request that isn't valid JSON-RPC, otherwise dispatch."""
        if not isinstance(request, dict):
            return self.failure(None, INVALID_REQUEST, 'invalid_request')
        request_id = request.get('id')
        if request.get('jsonrpc') != '2.0' or not isinstance(request.get('method'), str):
            return self.failure(request_id, INVALID_REQUEST, 'invalid_request')
        response = self.dispatch(request_id, request['method'], request.get('params'))
        return response if 'id' in request else None

    def handle(self, request):
        """The response to one decoded request, or None for a notification (a request without an id)."""
        try:
            return self.check_request(request)
        except Exception as error:  # noqa: BLE001 - an invalid-request reply that can't be built
            traceback.print_exc(file=sys.stderr)
            return self.internal_failure(request.get('id') if isinstance(request, dict) else None, error)

    def encode(self, response):
        try:
            text = json.dumps(response, allow_nan=False, default=str)
        except (TypeError, ValueError, RecursionError) as error:
            traceback.print_exc(file=sys.stderr)
            fallback = self.internal_failure(response.get('id'), error)
            text = json.dumps(json_safe(fallback), allow_nan=False)
        return text.encode('utf-8') + b'\n'

    def parse_failure(self):
        try:
            return self.failure(None, PARSE_ERROR, 'invalid_json')
        except Exception as error:  # noqa: BLE001 - a parse-error reply that can't be built
            traceback.print_exc(file=sys.stderr)
            return self.internal_failure(None, error)

    def handle_line(self, raw):
        """One line of stdin (bytes) -> one line of stdout (bytes, ending in a newline), or None."""
        if not raw.strip():
            return None
        try:
            request = json.loads(raw.decode('utf-8'))
        except (UnicodeDecodeError, ValueError, RecursionError):
            response = self.parse_failure()
        else:
            response = self.handle(request)
        return None if response is None else self.encode(response)


def main():
    responses = sys.stdout.buffer
    sys.stdout = sys.stderr
    with contextlib.ExitStack() as stack:
        service = Service(lambda: stack.enter_context(load_engine(default_engine_dir())))
        for raw in sys.stdin.buffer:
            line = service.handle_line(raw)
            if line is None:
                continue
            try:
                responses.write(line)
                responses.flush()
            except BrokenPipeError:
                return 0
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
