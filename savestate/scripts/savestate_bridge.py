"""Offline archive inspection and save editing for Runtime Control Savestate."""
import hashlib
import importlib
from pathlib import Path

import editor_bridge as bridge

original_open = bridge.open_source
original_handle = bridge.handle


def open_save(request, engine):
    if request["larp"] or request.get("slot") is None:
        return original_open(request, engine)
    path = Path(request["source"])
    data = bridge.core.read_file(path, bridge.platforms.MAX_UPLOAD)
    keys = bridge.read_keys(request["keys"]) if request.get("keys") else None
    save = bridge.platforms.extract(path.name, data, request["slot"], keys)
    jsav = save["jsav"]
    story = bridge.core.Story(path, jsav, hashlib.sha256(jsav).hexdigest(), bridge.core.parse_story(jsav, engine))
    return story, None, None, None, hashlib.sha256(data).hexdigest() + ":" + str(request["slot"])


def handle(request):
    method = request["method"]
    if method == "scan":
        path = Path(request["source"])
        data = bridge.core.read_file(path, bridge.platforms.MAX_UPLOAD)
        info = bridge.platforms.inspect(path.name, data)
        return {"format": info["kind"], "saves": info["saves"], "reason": info.get("why")}
    plan = dict(request.get("plan") or {})
    garage_edit = plan.pop("garage", None)
    if method == "inspect" or garage_edit:
        with bridge.load_engine(bridge.ROOT / "save-lab" / "vendor" / "save-garage") as engine:
            story, raw, header, keys, fingerprint = open_save(request, engine)
            garage = importlib.import_module("garage")
            if method == "inspect":
                report = bridge.core.inspect(story, engine, list_cheats=True)
                try:
                    vehicles = garage.read(story.data).get("vehicles", [])
                    report["garage"] = [
                        {key: car[key] for key in ("label", "key", "plate")}
                        for car in vehicles if car.get("plateEdit") and car.get("key")
                    ]
                except (ValueError, LookupError, garage.fl.FeatureError, garage.money.SaveError):
                    report["garage"] = None
                return {"fingerprint": fingerprint, "report": report}
            if fingerprint != request["fingerprint"]:
                raise ValueError("The source changed. Reopen the save before editing it.")
            result = story.data
            summary = []
            if plan:
                result, log = bridge.core.apply(story, plan, engine)
                summary = bridge.changes.describe(story.data, result, plan, log, engine, "en")
            try:
                result, log = garage.apply(result, garage_edit)
            except (garage.fl.FeatureError, garage.money.SaveError) as exc:
                raise ValueError(str(exc)) from exc
            summary.extend({"label": item.get("label", "Garage"), "before": item.get("from"), "after": item.get("to")} for item in log)
            if method == "write":
                if result == story.data:
                    raise ValueError("The selected edits did not change this save.")
                bridge.edited_copy(result, story, raw, header, keys, Path(request["output"]), engine)
            return {"changes": summary}
    return original_handle(request)


bridge.open_source = open_save
bridge.handle = handle
bridge.main()
