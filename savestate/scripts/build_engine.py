"""Build the local save engine on the host architecture."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

APP = Path(__file__).resolve().parents[1]
ROOT = APP.parent
DEST = APP / "build" / "engine"
LAB = "a9d7d5ad35401927ce447ed1e5918c2d481f038a"
GARAGE = "d4b6a4a9bf95450121252d25412ba4b655c681c4"


def run(*args):
    subprocess.run(args, check=True)


def checkout(url, commit, directory):
    run("git", "init", "--quiet", str(directory))
    run("git", "-C", str(directory), "fetch", "--quiet", "--depth=1", url, commit)
    run("git", "-C", str(directory), "checkout", "--quiet", "--detach", commit)
    actual = subprocess.check_output(["git", "-C", str(directory), "rev-parse", "HEAD"], text=True).strip()
    if actual != commit:
        raise RuntimeError("Unexpected upstream revision")


def copy_files(source, destination, names):
    destination.mkdir(parents=True, exist_ok=True)
    for name in names:
        origin = source / name
        if origin.is_dir():
            shutil.copytree(origin, destination / name, dirs_exist_ok=True, ignore=shutil.ignore_patterns("__pycache__"))
        else:
            shutil.copy2(origin, destination / name)


def main():
    with tempfile.TemporaryDirectory(prefix="savestate-engine-") as temp:
        temp = Path(temp)
        source = DEST / "source"
        if os.environ.get("SAVESTATE_USE_EXISTING_ENGINE") == "1":
            existing = ROOT / "dist" / "LARP Control" / "engine"
            copy_files(existing, source, ("save-lab", "xbox-format"))
        else:
            checkout("https://github.com/htsecurity/GTA-VI-Save-Lab.git", LAB, temp / "lab")
            checkout("https://github.com/NotHGM/save-garage.git", GARAGE, temp / "garage")
            copy_files(temp / "lab", source / "save-lab",
                       ("savelab", "vendor", "engine_loader.py", "lab_messages.py", "engine-sha256.json", "LICENSE"))
            copy_files(temp / "garage" / "engine", source / "xbox-format", ("platforms.py", "xboxsave.py"))
            copy_files(temp / "garage", source / "xbox-format", ("LICENSE", "NOTICE", "CREDITS.md"))
        copy_files(ROOT / "src", source, ("editor_bridge.py", "local_codec.py"))
        copy_files(APP / "scripts", source, ("savestate_bridge.py",))

        # Include Python standard-library imports discovered in the external source tree.
        import ast
        names = set()
        for file in source.rglob("*.py"):
            for node in ast.walk(ast.parse(file.read_text(encoding="utf-8-sig"))):
                if isinstance(node, ast.Import):
                    names.update(alias.name for alias in node.names)
                elif isinstance(node, ast.ImportFrom) and node.level == 0 and node.module:
                    names.add(node.module)
        hidden = [f"--hidden-import={name}" for name in sorted(names) if name.split(".")[0] in sys.stdlib_module_names]
        run(sys.executable, "-m", "PyInstaller", "--clean", "--noconfirm", "--onedir",
            "--name", "savestate-engine", "--workpath", str(temp / "build"), "--specpath", str(temp),
            "--distpath", str(temp / "dist"), "--collect-all", "cryptography", *hidden, str(APP / "scripts" / "engine_entry.py"))
        shutil.copytree(temp / "dist" / "savestate-engine", DEST / "helper", dirs_exist_ok=True)


if __name__ == "__main__":
    main()
