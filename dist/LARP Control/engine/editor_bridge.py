"""Local JSON bridge between LARP Control and the pinned Save Lab engine."""

import contextlib
import hashlib
import hmac
import json
import struct
import time
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "save-lab"))
sys.path.insert(0, str(ROOT / "xbox-format"))

sys.path.insert(0, str(ROOT))
from local_codec import unpack_block
import platforms
import xboxsave
from engine_loader import load_engine
from savelab import changes, core, stats
from savelab.errors import LabError
from savelab.i18n import translate
from savelab.service import json_safe

PARTS = ("0", "1", "manifest")


def read_keys(path):
    if not path:
        raise ValueError("Set up the Xbox format file to edit a LARP slot.")
    return xboxsave.parse_keys(core.read_file(Path(path), 256 * 1024))


def open_source(request, engine):
    path = Path(request["source"])
    if not request["larp"]:
        story = core.open_story(path, engine)
        return story, None, None, None, story.sha256
    keys = read_keys(request.get("keys"))
    files = {part: core.read_file(path / part, xboxsave.MAX_FILE if part == "0" else 65536) for part in PARTS}
    raw, header = platforms.read_version(files, path.parent.name)
    if header.version != xboxsave.XBOX:
        raise ValueError("This folder does not contain an Xbox story slot.")
    trailer = header.end - xboxsave.TAG
    if not hmac.compare_digest(xboxsave.save_tag(keys, raw[:trailer]), raw[trailer:header.end]):
        raise ValueError("The slot integrity check failed.")
    packed = xboxsave.pkcs7_unpad(xboxsave.ctr_crypt(keys, raw[xboxsave.HDR:trailer]))
    if packed is None or len(packed) != header.clear - xboxsave.HDR:
        raise ValueError("The packed slot size is invalid.")
    data = unpack_block(packed, header.decoded - xboxsave.HDR)
    xboxsave.check_jsav(data)
    name = "memory.dat" if header.slot == xboxsave.AUTOSAVE_SLOT else header.slot
    story = core.Story(path / name, data, hashlib.sha256(data).hexdigest(), core.parse_story(data, engine))
    fingerprint = ":".join(hashlib.sha256(files[part]).hexdigest() for part in PARTS)
    return story, raw, header, keys, fingerprint


def edited_copy(result, story, raw, header, keys, output, engine):
    if raw is None:
        core.write_new_file(output, result)
        if core.open_story(output, engine).data != result:
            raise ValueError("The exported copy did not pass read-back verification.")
        return
    head = bytearray(raw[:xboxsave.HDR])
    try:
        before = core.completion.figure(story.data, engine)
        after = core.completion.figure(result, engine)
        if after != before:
            struct.pack_into("<f", head, xboxsave.OFF_PERCENT, after)
    except (LabError, LookupError, TypeError, ValueError):
        pass
    packed = xboxsave.encode(result, bytes(head), keys, xboxsave.XBOX)
    packed = platforms.newest(packed, result, keys)
    files = platforms.slot_files(packed)
    output.mkdir()
    for part, data in files.items():
        core.write_new_file(output / part, data)
    read_back = {part: (output / part).read_bytes() for part in PARTS}
    verified, verified_header = platforms.read_version(read_back, platforms.container_folder(header.slot))
    if verified_header.slot != header.slot or xboxsave.decode(verified, keys)[0] != result:
        raise ValueError("The rebuilt Xbox slot did not pass read-back verification.")


def handle(request):
    method = request["method"]
    if method == "keys":
        read_keys(request.get("keys"))
        return {"ready": True}
    if method == "list":
        result = []
        for item in request["slots"]:
            try:
                header = xboxsave.parse_header(core.read_file(Path(item["source"]), xboxsave.MAX_FILE))
                xboxsave.check_story_header(header)
                result.append({"id": item["id"], "name": header.title, "slot": header.slot})
            except (ValueError, OSError, LabError, xboxsave.XboxSaveError):
                continue
        return {"slots": result}
    lang = request.get("lang") if request.get("lang") in ("en", "es") else "en"
    with load_engine(ROOT / "save-lab" / "vendor" / "save-garage") as engine:
        started = time.perf_counter()
        story, raw, header, keys, fingerprint = open_source(request, engine)
        if method == "inspect":
            report = core.inspect(story, engine, list_cheats=True)
            report["statTable"] = core.isolated(stats.listed_rows, story.data, engine)
            return {"report": report, "fingerprint": fingerprint, "decodeMs": int((time.perf_counter() - started) * 1000)}
        if method not in ("preview", "write"):
            raise ValueError("Unknown editor command.")
        if request["fingerprint"] != fingerprint:
            raise ValueError("The source changed. Reopen the save before editing it.")
        plan = request["plan"]
        result, log = core.apply(story, plan, engine)
        summary = changes.describe(story.data, result, plan, log, engine, lang)
        if method == "write":
            if result == story.data:
                raise ValueError("The selected edits did not change this save.")
            edited_copy(result, story, raw, header, keys, Path(request["output"]), engine)
        return {"changes": json_safe(summary)}


def main():
    lang = "en"
    try:
        sys.stdin.reconfigure(encoding="utf-8")
        sys.stdout.reconfigure(encoding="utf-8")
        request = json.loads(sys.stdin.readline())
        if isinstance(request, dict) and request.get("lang") in ("en", "es"):
            lang = request["lang"]
        with contextlib.redirect_stdout(sys.stderr):
            result = handle(request)
        reply = {"result": json_safe(result)}
    except LabError as error:
        reply = {"error": translate(lang, error.message_id, **error.values)}
    except (OSError, ValueError, KeyError, TypeError, struct.error, xboxsave.XboxSaveError) as error:
        reply = {"error": str(error)}
    print(json.dumps(reply, ensure_ascii=True, allow_nan=False), flush=True)


if __name__ == "__main__":
    main()

