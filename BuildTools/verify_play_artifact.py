#!/usr/bin/env python3
"""Read-only Play artifact checks. Never builds, signs, uploads or reads a keystore.

Exit 0: listed static checks passed; 1: failed check; 2: incomplete/error.
This does not certify Play policies, device behavior, or compressed download size.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

ANDROID = "{http://schemas.android.com/apk/res/android}"


def run(command):
    print("Running " + Path(command[0]).name, flush=True)
    result = subprocess.run([str(x) for x in command], capture_output=True,
                            encoding="utf-8", errors="replace", timeout=120)
    output = result.stdout + "\n" + result.stderr
    if result.returncode:
        # Do not echo command-line arguments or arbitrary tool diagnostics.
        raise RuntimeError(Path(command[0]).name + " failed (exit " + str(result.returncode) + ")")
    return output


def debug_certificate(text):
    return re.search(r"\bCN\s*=\s*Android Debug(?:\s*[,;\r\n]|$)", text, re.I) is not None


def elf_loads(stream):
    header = stream.read(64)
    if len(header) != 64 or header[:6] != b"\x7fELF\x02\x01":
        raise ValueError("Expected little-endian ELF64")
    machine = struct.unpack_from("<H", header, 18)[0]
    offset = struct.unpack_from("<Q", header, 32)[0]
    stride, count = struct.unpack_from("<HH", header, 54)
    if stride < 56 or count == 0 or offset + stride * count > 16 * 1024 * 1024:
        raise ValueError("Invalid ELF program headers")
    stream.seek(offset)
    table = stream.read(stride * count)
    if len(table) != stride * count:
        raise ValueError("Truncated ELF program headers")
    loads = []
    for i in range(count):
        row = struct.unpack_from("<IIQQQQQQ", table, i * stride)
        if row[0] == 1:  # PT_LOAD
            loads.append({"offset": row[2], "vaddr": row[3], "align": row[7]})
    return machine, loads


def elf_16k(loads):
    return bool(loads) and all(load["align"] >= 16384 and
        load["align"] & (load["align"] - 1) == 0 and
        (load["vaddr"] - load["offset"]) % load["align"] == 0 for load in loads)


def manifest_metadata(text):
    root = ET.fromstring(text)
    uses = root.find("uses-sdk")
    app = root.find("application")
    metadata = {} if app is None else {
        node.get(ANDROID + "name"): node.get(ANDROID + "value")
        for node in app.findall("meta-data")}
    return {
        "package": root.get("package"),
        "versionCode": int(root.get(ANDROID + "versionCode", "0")),
        "versionName": root.get(ANDROID + "versionName"),
        "minSdk": int(uses.get(ANDROID + "minSdkVersion", "0")) if uses is not None else 0,
        "targetSdk": int(uses.get(ANDROID + "targetSdkVersion", "0")) if uses is not None else 0,
        "debuggable": app is not None and app.get(ANDROID + "debuggable", "false") != "false",
        "testOnly": app is not None and app.get(ANDROID + "testOnly", "false") != "false",
        "permissions": sorted(node.get(ANDROID + "name", "") for node in root
                              if node.tag.startswith("uses-permission")),
        "billingVersion": metadata.get("com.google.android.play.billingclient.version"),
        "label": None if app is None else app.get(ANDROID + "label")}


def apk_metadata(text):
    def value(pattern, default=None):
        match = re.search(pattern, text)
        return match.group(1) if match else default
    return {
        "package": value(r"package: name='([^']+)'"),
        "versionCode": int(value(r"versionCode='(\d+)'", "0")),
        "versionName": value(r"versionName='([^']*)'"),
        "minSdk": int(value(r"(?:minSdkVersion|sdkVersion):'(\d+)'", "0")),
        "targetSdk": int(value(r"targetSdkVersion:'(\d+)'", "0")),
        "debuggable": "application-debuggable" in text,
        "testOnly": "application-testOnly" in text,
        "permissions": sorted(set(re.findall(r"uses-permission[^:]*: name='([^']+)'", text))),
        "billingVersion": None,
        "label": value(r"application-label:'([^']*)'")}


def inspect(args):
    artifact = args.artifact.resolve(strict=True)
    player = args.android_player.resolve(strict=True)
    buildtools = player / "SDK" / "build-tools" / args.build_tools
    java = player / "OpenJDK" / "bin" / "java.exe"
    bundletool = args.bundletool or player / "Tools" / "bundletool-all-1.17.2.jar"
    report = {"artifact": str(artifact), "bytes": artifact.stat().st_size,
              "sha256": None, "checks": [], "nativeLibraries": [],
              "notVerified": ["Android/device behavior including 16 KB runtime",
                              "Play compressed download size and generated splits",
                              "Data safety, privacy, age rating and Console review",
                              "Saved-game migration and Play app-signing certificate"]}
    def check(name, passed, detail=None):
        report["checks"].append({"name": name, "status": "pass" if passed else "fail", "detail": detail})
    print("Reading artifact SHA-256", flush=True)
    with artifact.open("rb") as file:
        digest = hashlib.sha256()
        for block in iter(lambda: file.read(1024 * 1024), b""):
            digest.update(block)
        report["sha256"] = digest.hexdigest()
    aab = artifact.suffix.lower() == ".aab"
    check("publishing_format_aab", aab)
    if aab:
        command = [java, "-jar", bundletool]
        run(command + ["validate", "--bundle=" + str(artifact)])
        check("bundletool_validate", True)
        metadata = manifest_metadata(run(command + ["dump", "manifest", "--bundle=" + str(artifact)]))
        config = run(command + ["dump", "config", "--bundle=" + str(artifact)])
        check("bundle_requests_16k_zip_alignment", "PAGE_ALIGNMENT_16K" in config)
        verify = run([player / "OpenJDK/bin/jarsigner.exe", "-J-Duser.language=en",
                      "-verify", artifact])
        check("jar_signature_verified", "jar verified." in verify.lower()
              and "unsigned entries" not in verify.lower() and "jar is unsigned" not in verify.lower())
        check("signing_certificate_time_valid", not re.search(r"expired|not yet valid", verify, re.I))
        certs = run([player / "OpenJDK/bin/keytool.exe", "-J-Duser.language=en", "-J-Duser.country=US",
                     "-printcert", "-jarfile", artifact])
        fingerprints = [value.replace(":", "").lower() for value in
                        re.findall(r"SHA256:\s*([a-fA-F0-9:]+)", certs)]
        check("not_android_debug_certificate", not debug_certificate(certs))
    else:
        if artifact.suffix.lower() != ".apk":
            raise ValueError("Only APK/AAB artifacts are supported")
        metadata = apk_metadata(run([buildtools / "aapt2.exe", "dump", "badging", artifact]))
        tree = run([buildtools / "aapt2.exe", "dump", "xmltree", "--file", "AndroidManifest.xml", artifact])
        for attribute in ("debuggable", "testOnly"):
            match = re.search(r"android:" + attribute + r"\([^)]*\)\s*=\s*(?:\(type 0x12\))?([^\s]+)", tree)
            if match:
                raw = match.group(1).lower()
                if raw not in ("true", "false") and not re.fullmatch(r"0x[0-9a-f]+", raw):
                    raise ValueError("Unrecognized manifest boolean: " + attribute)
                metadata[attribute] = raw == "true" or (raw.startswith("0x") and int(raw, 16) != 0)
        signature = run([java, "-jar", buildtools / "lib/apksigner.jar", "verify", "--print-certs", artifact])
        check("apk_signature_verified", True)
        fingerprints = re.findall(r"certificate SHA-256 digest:\s*([a-fA-F0-9]+)", signature)
        check("not_android_debug_certificate", not debug_certificate(signature))
        run([buildtools / "zipalign.exe", "-c", "-P", "16", "4", artifact])
        check("apk_zipalign_16k", True)
    report["manifest"] = metadata
    report["signingCertificateSha256"] = fingerprints
    if args.expected_certificate_sha256:
        expected = args.expected_certificate_sha256.replace(":", "").lower()
        if not re.fullmatch(r"[a-f0-9]{64}", expected):
            raise ValueError("Expected certificate SHA-256 must contain 64 hex digits")
        check("upload_certificate_matches_reference", len(fingerprints) == 1 and expected == fingerprints[0].lower())
    else:
        report["checks"].append({"name": "upload_certificate_matches_reference", "status": "incomplete",
                                 "detail": "Supply the public upload-certificate SHA-256 from Console"})
    check("package_matches_reference", metadata["package"] == args.expected_package)
    check("not_developer_identifier", not (metadata["package"] or "").endswith(".devbuild"))
    check("target_sdk", metadata["targetSdk"] >= max(36, args.minimum_target_sdk), metadata["targetSdk"])
    check("min_sdk_preserved", metadata["minSdk"] == 25, metadata["minSdk"])
    check("version_code_monotonic", args.last_uploaded_version_code < metadata["versionCode"] <= 2100000000)
    check("release_not_debuggable", not metadata["debuggable"])
    check("release_not_test_only", not metadata["testOnly"])
    if (metadata["label"] or "").startswith("@"):
        report["checks"].append({"name": "release_name", "status": "incomplete",
            "detail": "Manifest label references a resource; verify resolved label on a generated APK/device"})
    else:
        check("release_name", metadata["label"] == "Monsters of Eronya", metadata["label"])
    allowed = {"android.permission.INTERNET", "android.permission.ACCESS_NETWORK_STATE", "android.permission.VIBRATE"}
    allowed.update(args.allow_permission)
    unexpected = sorted(set(metadata["permissions"]) - allowed)
    check("permissions_reviewed", not unexpected, unexpected)
    if args.require_billing:
        check("billing_permission_required", "com.android.vending.BILLING" in metadata["permissions"])
    if "com.android.vending.BILLING" in metadata["permissions"]:
        version = metadata["billingVersion"] or ""
        major = re.match(r"^(\d+)\.", version)
        check("billing_supported_2026_11", major is not None and int(major.group(1)) >= 8, version)
    with zipfile.ZipFile(artifact) as archive:
        entries = archive.infolist()
        names = [x.filename for x in entries]
        check("no_duplicate_zip_entries", len(names) == len(set(names)))
        print("Checking ZIP CRC", flush=True)
        check("zip_crc", archive.testzip() is None)
        native = [x for x in entries if x.filename.endswith(".so")]
        check("native_libraries_present", bool(native))
        abis = set()
        print("Checking native ELF headers", flush=True)
        for entry in native:
            match = re.search(r"(?:^|/)lib/([^/]+)/[^/]+\.so$", entry.filename)
            abi = match.group(1) if match else "unknown"
            abis.add(abi)
            row = {"path": entry.filename, "abi": abi, "bytes": entry.file_size}
            try:
                with archive.open(entry) as stream:
                    machine, loads = elf_loads(stream)
                row["loadAlignments"] = [load["align"] for load in loads]
                row["elf16k"] = elf_16k(loads)
                row["machineMatchesAbi"] = machine == {"arm64-v8a": 183, "x86_64": 62}.get(abi)
            except (ValueError, struct.error) as ex:
                row.update(elf16k=False, machineMatchesAbi=False, error=str(ex))
            report["nativeLibraries"].append(row)
        # This project's release recipe deliberately targets ARM64 only.
        check("arm64_only_recipe", abis == {"arm64-v8a"}, sorted(abis))
        check("all_native_elf_16k", bool(native) and all(x["elf16k"] for x in report["nativeLibraries"]))
        check("all_native_machines_match", bool(native) and all(x["machineMatchesAbi"] for x in report["nativeLibraries"]))
    statuses = [x["status"] for x in report["checks"]]
    report["status"] = "fail" if "fail" in statuses else "incomplete" if "incomplete" in statuses else "pass_static_checks_only"
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("artifact", type=Path)
    parser.add_argument("--android-player", required=True, type=Path)
    parser.add_argument("--build-tools", default="36.0.0")
    parser.add_argument("--bundletool", type=Path)
    parser.add_argument("--expected-package", required=True)
    parser.add_argument("--last-uploaded-version-code", required=True, type=int)
    parser.add_argument("--minimum-target-sdk", default=36, type=int)
    parser.add_argument("--expected-certificate-sha256")
    parser.add_argument("--require-billing", action="store_true")
    parser.add_argument("--allow-permission", action="append", default=[])
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    if args.minimum_target_sdk < 36:
        parser.error("This release gate requires target SDK >= 36 as of 2026-11-26")
    if args.last_uploaded_version_code < 0:
        parser.error("last-uploaded-version-code must be >= 0; use 0 only after confirming no prior uploads")
    if args.output.exists():
        parser.error("Output already exists; choose a new report path")
    try:
        report = inspect(args)
    except (OSError, ValueError, RuntimeError, zipfile.BadZipFile, subprocess.TimeoutExpired, ET.ParseError) as ex:
        report = {"status": "incomplete", "error": str(ex), "notVerified": ["Artifact checks did not complete"]}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(report["status"] + ": " + str(args.output.resolve()))
    return 1 if report["status"] == "fail" else 0 if report["status"] == "pass_static_checks_only" else 2


if __name__ == "__main__":
    sys.exit(main())
