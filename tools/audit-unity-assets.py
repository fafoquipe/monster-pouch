"""Read-only audit of the Unity import tree. Run with Python 3.9+."""
from collections import Counter, defaultdict
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys


ROOT = Path(__file__).resolve().parents[1]
GUID = re.compile(rb"^guid:\s*([a-f0-9]{32})\s*$", re.MULTILINE | re.IGNORECASE)


def same_contents(groups):
    """Hash only files that already share their length with a possible copy."""
    for size in sorted(groups, reverse=True):
        if len(groups[size]) < 2:
            continue
        by_digest = defaultdict(list)
        for name in sorted(groups[size]):
            digest = hashlib.sha256()
            with (ROOT / name).open("rb") as stream:
                for block in iter(lambda: stream.read(1024 * 1024), b""):
                    digest.update(block)
            by_digest[digest.hexdigest()].append(name)
        for files in by_digest.values():
            if len(files) > 1:
                yield {"bytes_per_file": size, "paths": files}


def inspect(include_duplicates):
    sizes = Counter()
    files = Counter()
    by_size = defaultdict(list)
    guids = defaultdict(list)
    entries = set()
    recovery, bad_meta, largest, android_library_contents = [], [], [], []
    for path in (ROOT / "Assets").rglob("*"):
        parts = path.relative_to(ROOT).parts
        if any(item.startswith(".") or item.endswith("~") for item in parts):
            continue
        name = "/".join(parts)
        # Android library contents are imported together under the directory's GUID.
        if any(part.endswith(".androidlib") for part in parts[1:-1]):
            android_library_contents.append(name)
        else:
            entries.add(name)
        if path.is_dir():
            continue
        size = path.stat().st_size
        group = "/".join(parts[:2]) if len(parts) > 2 else "Assets (root)"
        sizes[group] += size
        files[group] += 1
        if path.suffix == ".meta":
            with path.open("rb") as stream:
                match = GUID.search(stream.read(2048))
            if match:
                guids[match[1].decode("ascii").lower()].append(name)
            else:
                bad_meta.append(name)
            continue
        if (name.startswith(("Assets/_Recovery/", "Assets/Scenes/backups/"))
                or (len(parts) == 2 and path.match("InitTestScene*.unity"))):
            recovery.append(name)
        if size >= 65536:
            largest.append((size, name))
            if include_duplicates:
                by_size[size].append(name)
    meta = {name for name in entries if name.endswith(".meta")}
    return {
        "files": sum(files.values()),
        "bytes": sum(sizes.values()),
        "groups": {key: {"bytes": value, "files": files[key]} for key, value in sizes.most_common()},
        "largest_sources": [{"bytes": size, "path": name} for size, name in sorted(largest, reverse=True)[:25]],
        "metadata": len(meta),
        "android_library_contents": sorted(android_library_contents),
        "missing_meta": sorted(name for name in entries - meta if name + ".meta" not in meta),
        "orphan_meta": sorted(name for name in meta if name[:-5] not in entries),
        "invalid_guid": sorted(bad_meta),
        "duplicate_guid": {key: sorted(paths) for key, paths in sorted(guids.items()) if len(paths) > 1},
        "recovery_files": sorted(recovery),
        "duplicate_sources_64KiB_or_more": list(same_contents(by_size)) if include_duplicates else None,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--duplicates", action="store_true", help="Compare equal-sized sources of 64 KiB or more.")
    parser.add_argument("--strict", action="store_true", help="Fail on metadata issues or recovery files.")
    args = parser.parse_args()
    if not (ROOT / "ProjectSettings/ProjectVersion.txt").is_file():
        parser.error("Run from a Unity project with this script under tools/.")
    report = inspect(args.duplicates)
    print(json.dumps(report, indent=2))
    if args.strict and any(report[key] for key in
                           ("missing_meta", "orphan_meta", "invalid_guid", "duplicate_guid", "recovery_files")):
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
