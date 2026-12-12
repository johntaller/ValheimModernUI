"""Build, reuse and verify the two private Valheim QA clients."""
import argparse
import re
import socket
from pathlib import Path
import shutil
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
SCRATCH = ROOT / ".scratch"
PAIR = SCRATCH / "multiplayer"
WIN = sys.platform == "win32"
EXE = "valheim.exe" if WIN else "valheim.app"
ROLES = ("host", "client")


def require(ok, message):
    if not ok:
        raise SystemExit(message)


def check_path(path):
    require(not path.is_symlink() and path.resolve() == path, f"Unsafe path: {path}")
    if path.is_file():
        require(path.stat().st_nlink == 1, f"Linked file: {path}")


def prepare():
    require(WIN or sys.platform == "darwin", "Requires Windows or macOS")
    for folder in (SCRATCH, PAIR):
        check_path(folder)
        folder.mkdir(exist_ok=True)
    copies = {p.parent for p in SCRATCH.rglob(EXE)}
    expected = {PAIR / r for r in ROLES}
    require(copies <= expected, f"Existing copies outside managed pair: {copies - expected}. Stop and inspect.")
    game = Path(subprocess.check_output(
        ["dotnet", "msbuild", "ValheimNewUI.csproj", "-getProperty:GameDir"],
        cwd=ROOT, text=True).strip())
    require((game / EXE).exists(), "Set VALHEIM_GAME_DIR to the game installation")
    for role in ROLES:
        folder = PAIR / role
        check_path(folder)
        if folder.exists():
            require((folder / ".qa").is_file() and (folder / EXE).exists(),
                    f"Unrecognized or incomplete copy: {folder}")
            print("Reusing", folder, flush=True)
        else:
            print("Creating", folder, flush=True)
            folder.mkdir()
            files = [EXE, "BepInEx/core", "doorstop_config.ini", "steam_appid.txt"]
            files += (["valheim_Data", "UnityPlayer.dll", "MonoBleedingEdge", "winhttp.dll"]
                      if WIN else ["start_game_bepinex.sh", "doorstop_libs"])
            for name in files:
                src = game / name
                if src.is_dir():
                    shutil.copytree(src, folder / name, symlinks=True)
                else:
                    shutil.copy2(src, folder / name)
            (folder / "BepInEx/plugins").mkdir()
            (folder / "qa-saves").mkdir()
            (folder / ".qa").write_text(role)
        saves = folder / "qa-saves"
        check_path(saves)
        require(saves.is_dir() and (folder / ".qa").read_text() == role, "Wrong copy")
        for path in saves.rglob("*"):
            check_path(path)
            relative = path.relative_to(saves).parts
            first = relative[0].lower()
            if first.startswith("characters") or first.startswith("worlds"):
                require(first in ("characters_local", "worlds_local"), "Unexpected save storage")
                if len(relative) == 1:
                    continue
                if first == "characters_local":
                    character = "devblackt" if role == "host" else "devblackt2"
                    allowed = re.fullmatch(character + r"(_backup_[\w-]+)?\.fch(\.old)?", relative[1].lower())
                else:
                    allowed = role == "host" and re.fullmatch(
                        r"devworld(_backup_[\w-]+)?(\.(db|fwl)(\.old)?)?", relative[1].lower())
                require(allowed, f"Unexpected save in {role}. Stop.")
        for path in (folder / "player.log", folder / "BepInEx/plugins", folder / EXE):
            check_path(path)
        plugins = {p.name for p in (folder / "BepInEx/plugins").iterdir()}
        require(plugins <= {"ValheimNewUI.dll", "ValheimNewUI.LocalTest.dll"}, "Unexpected QA plugin")


def deploy():
    for project, dll in [(".", "ValheimNewUI.dll"), ("tools/local-multiplayer", "ValheimNewUI.LocalTest.dll")]:
        subprocess.run(["dotnet", "build", project, "-c", "Release", "-v:q"], cwd=ROOT, check=True)
        for role in ROLES:
            dest = PAIR / role / "BepInEx/plugins" / dll
            check_path(dest)
            shutil.copy2(ROOT / project / "bin/Release/netstandard2.1" / dll, dest)


def launch(role, solo=False):
    folder = PAIR / role
    (folder / "qa-saves/quit").unlink(missing_ok=True)
    log = folder / "BepInEx/LogOutput.log"
    check_path(log)
    log.unlink(missing_ok=True)
    cmd = [str(folder / EXE)] if WIN else ["/bin/bash", "./start_game_bepinex.sh"]
    cmd += ["-newui-local-" + ("solo" if solo else role), "-savedir", str(folder / "qa-saves"),
            "-logFile", str(folder / "player.log"), "-screen-fullscreen", "0",
            "-screen-width", "960", "-screen-height", "540", "-force-d3d11" if WIN else "-force-metal"]
    print("Launching", role, flush=True)
    return subprocess.Popen(cmd, cwd=folder)


def wait_for(processes, role, marker, timeout=420):
    log = PAIR / role / "BepInEx/LogOutput.log"
    until = time.monotonic() + timeout
    while time.monotonic() < until:
        for key, proc in processes.items():
            require(proc.poll() is None, f"{key} exited. Check {PAIR / key}/player.log")
        if log.exists():
            data = log.read_text(errors="replace")
            require("QA failed" not in data and "could not listen" not in data and "could not connect" not in data,
                    f"Test failed. See {log}")
            if marker in data:
                print(marker, flush=True)
                return
        time.sleep(1)
    raise SystemExit(f"Timeout waiting for {marker}. See {log}")


def run(solo=False):
    # Keep one launcher in control through both game shutdowns.
    with socket.socket() as lock:
        try:
            lock.bind(("127.0.0.1", 24680))
            lock.listen()
            with socket.socket() as port:
                port.bind(("127.0.0.1", 24679))
        except OSError as error:
            raise SystemExit(f"Another run or occupied QA port: {error}")
        run_clients(solo)


def run_clients(solo):
    prepare()
    deploy()
    processes = {}
    try:
        processes["host"] = launch("host", solo)
        wait_for(processes, "host", "QA spawned DEVBLACKT in DEVWORLD")
        if solo:
            wait_for(processes, "host", "QA verified DEVBLACKT in DEVWORLD solo with HUD and inventory")
        else:
            processes["client"] = launch("client")
            for role, name in zip(ROLES, ("DEVBLACKT", "DEVBLACKT2")):
                wait_for(processes, role, f"QA verified {name} in DEVWORLD with both players")

    finally:
        failures = []
        for role, process in reversed(processes.items()):
            if process.poll() is None:
                (PAIR / role / "qa-saves/quit").touch()
                try:
                    process.wait(timeout=90)
                except subprocess.TimeoutExpired:
                    failures.append(f"{role} did not exit")
            if process.returncode:
                failures.append(f"{role} exit code {process.returncode}")
        if failures:
            raise SystemExit(", ".join(failures))
    for role in processes:
        log = (PAIR / role / "player.log").read_text(errors="replace")
        require("Exception:" not in log, f"Exception in {role}/player.log")
    print("PASS", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--solo", action="store_true", help="Check HUD and inventory with one isolated client")
    run(parser.parse_args().solo)
