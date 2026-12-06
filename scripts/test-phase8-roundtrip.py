"""Run the supported Phase 8 sync flows on an isolated test stack."""

import argparse
import concurrent.futures
import json
import os
import re
import ssl
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--server", required=True)
    parser.add_argument("--root-ca", required=True)
    parser.add_argument("--intermediate", required=True)
    parser.add_argument("--serial", required=True)
    parser.add_argument("--log", required=True, type=Path)
    parser.add_argument("--study-materials", action="store_true")
    parser.add_argument("--windows-profile", type=Path)
    args = parser.parse_args()
    admin_token = os.environ.get("LC_ACCEPTANCE_ADMIN_TOKEN")
    if not admin_token or not args.server.startswith("https://"):
        parser.error("set LC_ACCEPTANCE_ADMIN_TOKEN for the isolated HTTPS test server")

    repo = Path(__file__).resolve().parents[1]
    sdk = Path(os.environ.get("ANDROID_HOME") or Path(os.environ["LOCALAPPDATA"]) / "Android/Sdk")
    adb = [str(sdk / "platform-tools/adb.exe"), "-s", args.serial]
    tls = ssl.create_default_context(cafile=args.root_ca)
    result = subprocess.check_output(
        [sys.executable, repo / "scripts/spki_pin.py", args.intermediate], encoding="utf-8"
    )
    pin = re.search(r"SPKI SHA-256 \(hex\).*?([0-9a-f]{64})", result, re.I)[1]

    fixture = {}
    found_fixture = threading.Event()
    lock = threading.Lock()
    protected_values = {admin_token}
    args.log.write_text("", encoding="utf-8")

    def evidence(line):
        with lock:
            for value in protected_values:
                line = line.replace(value, "<redacted>")
            with args.log.open("a", encoding="utf-8") as file:
                print(line, file=file)
            print(line, flush=True)

    def admin(route, payload):
        request = urllib.request.Request(
            f"{args.server}/api/v1/admin/{route}",
            data=json.dumps(payload).encode(),
            headers={"Authorization": f"Bearer {admin_token}", "Content-Type": "application/json"},
        )
        try:
            with urllib.request.urlopen(request, context=tls, timeout=10) as response:
                return json.load(response)
        except urllib.error.HTTPError as error:
            if error.code == 409:
                return None
            raise RuntimeError(f"Admin API returned HTTP {error.code}") from None

    def create(label):
        issued = admin("pairing-codes", {"label": label, "expires_in_seconds": 600})
        with lock:
            protected_values.add(issued["code"])
        return issued["pairing_id"], issued["code"]

    def approve(pairing_id):
        for _ in range(50):
            approved = admin(f"pairing-codes/{pairing_id}/approve", {
                "scopes": ["sync:read", "sync:write", "blob:read", "blob:write"],
            })
            if approved:
                evidence("Admin approved the request on the isolated stack.")
                return
            time.sleep(2)
        raise TimeoutError("Pairing was not redeemed before the approval timeout.")

    def run(command, *, environment=None, on_line=None):
        with subprocess.Popen(command, cwd=repo, env=environment, stdout=subprocess.PIPE,
                              stderr=subprocess.STDOUT, encoding="utf-8", errors="replace") as process:
            for line in process.stdout:
                evidence(line.rstrip())
                if on_line:
                    on_line(line)
            return process.wait()

    def receive_fixture(line):
        match = re.search(r"lc.fixture=([A-Za-z0-9-]+) ([0-9a-f]{64}) (\d+)", line)
        if match:
            fixture.update(id=match[1], sha=match[2], size=match[3])
            found_fixture.set()

    def run_android(code):
        return run(adb + ["shell", "am", "instrument", "-w", "-r", "-e", "class",
                          "com.lecturecompanion.core.data.sync.ZimaOsDeviceTest#fullFlow",
                          "-e", "lc.server", args.server, "-e", "lc.pin", pin,
                          "-e", "lc.code", code, "-e", "lc.windowsRoundTrip", "1",
                          "-e", "lc.studyMaterials", "1" if args.study_materials else "0",
                          "com.lecturecompanion.core.data.test/androidx.test.runner.AndroidJUnitRunner"],
                   on_line=receive_fixture)

    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as executor:
        android_id, android_code = create("LC080 isolated Android")
        android = executor.submit(run_android, android_code)
        android_approval = executor.submit(approve, android_id)
        deadline = time.monotonic() + 140
        while not found_fixture.wait(0.5):
            if android.done() or time.monotonic() > deadline:
                raise TimeoutError("Android did not supply the synthetic fixture.")
        android_approval.result()
        windows_id, windows_code = create("LC080 isolated Windows")
        windows_approval = executor.submit(approve, windows_id)
        env = {key: value for key, value in os.environ.items() if not key.startswith("LC_")}
        env.update(LC_SERVER=args.server, LC_PORT=str(urllib.parse.urlsplit(args.server).port or 443),
                   LC_PIN=pin, LC_PAIRING_CODE=windows_code, LC_EXPECT_LECTURE=fixture["id"],
                   LC_EXPECT_TITLE="Conflict local", LC_EXPECT_SHA=fixture["sha"], LC_EXPECT_SIZE=fixture["size"],
                   LC_VERIFY_WINDOWS_ROUNDTRIP="1", LC_VERIFY_STUDY_MATERIALS="1" if args.study_materials else "0")
        if args.windows_profile:
            env["LC_TEST_MIGRATED_PROFILE"] = str(args.windows_profile.resolve())
        windows = run(["dotnet", "test", "windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj",
                       "--no-build", "--filter", "FullyQualifiedName~Real_zimaos_pull_imports_android_audio_and_notes",
                       "--logger", "console;verbosity=detailed", "--nologo"], environment=env)
        windows_approval.result()
        if windows != 0 or android.result(timeout=90) != 0:
            raise RuntimeError("An Android or Windows sync test failed.")

    detail = args.log.read_text(encoding="utf-8")
    if "WINDOWS_NOTE_AND_BOOKMARK_CONFIRMED_IN_ROOM" not in detail or "OK (1 test)" not in detail:
        raise RuntimeError("The Windows changes did not return to Android.")
    if args.study_materials:
        if "STUDY_MATERIALS_CONFIRMED_IN_ROOM_AND_FILES" not in detail or "WINDOWS_STUDY_INCREMENTAL_ONE_BLOB" not in detail:
            raise RuntimeError("Missing study-material or incremental-sync proof.")
        windows = {kind: (sha, size) for kind, sha, size in re.findall(r"WINDOWS_STUDY (\w+) ([a-f0-9]{64}) (\d+)", detail)}
        android = {kind: (sha, size) for kind, sha, size in re.findall(r"ANDROID_STUDY (\w+) ([a-f0-9]{64}) (\d+)", detail)}
        if len(windows) != 6 or windows != android:
            raise RuntimeError("Material SHA-256 or size differs between platforms.")
        evidence("PASS Windows -> ZimaOS -> Android with six matching study-file SHA-256 values.")
    evidence("PASS Android -> ZimaOS -> Windows -> Android with confirmed M4A SHA-256.")


if __name__ == "__main__":
    main()
