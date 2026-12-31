#!/usr/bin/env python3
"""Keeps the version numbers and checksums in this repository together.

Two versions matter: the one the next build gets, and the one that users can download now
(packages, README, website). Python 3.9 or later, no other packages.

  python tools/version.py show                             version of the next build
  python tools/version.py check [--tag v1.9.0]             CI: does everything fit together?
  python tools/version.py set 1.9.0                        before a release
  python tools/version.py published 1.9.0 SHA256SUMS.txt   after it, with the file from the release
"""

import argparse
import datetime
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# (V) = version, (S) = SHA-256 of ClipTyper-Setup.exe, (P) = SHA-256 of ClipTyper-Portable.exe
PARTS = {"V": r"\d+\.\d+\.\d+", "S": r"[0-9a-f]{64}", "P": r"[0-9a-f]{64}"}

NEXT_BUILD = [
    ("ClipTyper.csproj", r"<Version>(V)</Version>"),
    ("setup.iss", r'#define MyAppVersion "(V)"'),
]

NUSPEC = "packaging/chocolatey/cliptyper/cliptyper.nuspec"
CHOCO_INSTALL = "packaging/chocolatey/cliptyper/tools/chocolateyinstall.ps1"
SCOOP = "packaging/scoop/cliptyper.json"

PUBLISHED = [
    (NUSPEC, r"<version>(V)</version>"),
    (NUSPEC, r"/releases/tag/v(V)</releaseNotes>"),
    (CHOCO_INSTALL, r"/releases/download/v(V)/ClipTyper-Setup\.exe"),
    (CHOCO_INSTALL, r"checksum64\s*=\s*'(S)'"),
    (SCOOP, r'"version": "(V)"'),
    (SCOOP, r"/releases/download/v(V)/ClipTyper-Portable\.exe"),
    (SCOOP, r'"hash": "(P)"'),
    ("README.md", r"\*\*ClipTyper-Setup\.exe \(v(V)\)\*\* SHA-256: `(S)`"),
    ("llms.txt", r"Current version: (V)\."),
    ("docs/index.html", r'"softwareVersion": "(V)"'),
    ("docs/index.html", r'class="version-line">v(V) '),
    ("docs/index.html", r'class="section-sub">ClipTyper v(V) for Windows'),
    ("docs/index.html", r"<span>v(V) <code>ClipTyper-Setup\.exe</code> SHA-256:"),
    ("docs/index.html", r'id="setup-sha256">(S)<'),
]

# Results of a VirusTotal scan: somebody has to read them, so they are only checked
SCANNED = [
    ("README.md", r"VirusTotal: \[[^\]]+\]\([^)]+/file/(S)\) on the v(V) installer"),
    ("SECURITY.md", r"VirusTotal \(latest installer, v(V)\): \[[^\]]+\]\([^)]+/file/(S)\) \(`(S)`\)"),
    ("SECURITY.md", r"Portable: \[[^\]]+\]\([^)]+/file/(P)\)"),
    ("docs/index.html", r"v(V) Setup scanned"),
]

SITEMAP = "docs/sitemap.xml"


def read(name):
    # As bytes: line endings and the BOM of setup.iss stay as they are
    return (ROOT / name).read_bytes().decode("utf-8")


def write(name, text):
    (ROOT / name).write_bytes(text.encode("utf-8"))


def find(name, pattern, problems):
    """The one match of the pattern in the file, and the kinds (V, S, P) of its groups."""
    kinds = re.findall(r"\((V|S|P)\)", pattern)
    regex = re.sub(r"\((V|S|P)\)", lambda m: f"({PARTS[m.group(1)]})", pattern)
    matches = list(re.finditer(regex, read(name)))
    if len(matches) != 1:
        problems.append(f"{name}: {len(matches)} places instead of one look like {pattern}")
        return None, kinds
    return matches[0], kinds


def compare(places, expected, problems):
    """Every place must show the expected values; an empty value takes the first one found."""
    for name, pattern in places:
        match, kinds = find(name, pattern, problems)
        if match is None:
            continue
        for kind, value in zip(kinds, match.groups()):
            if not expected.setdefault(kind, value) == value:
                line = match.string.count("\n", 0, match.start()) + 1
                problems.append(f"{name}:{line}: {value}, but it should be {expected[kind]}")


def replace(places, values):
    problems = []
    for name, pattern in places:
        match, kinds = find(name, pattern, problems)
        if match is None:
            continue
        text = match.string
        for number, kind in reversed(list(enumerate(kinds, start=1))):
            text = text[:match.start(number)] + values[kind] + text[match.end(number):]
        write(name, text)
    return problems


def numbers(version):
    return tuple(int(part) for part in version.split("."))


def next_version(problems):
    match, _ = find(*NEXT_BUILD[0], problems)
    return match.group(1) if match else None


def check(tag=None):
    problems = []

    version = next_version(problems)
    if version is None:
        return problems
    compare(NEXT_BUILD, {"V": version}, problems)

    # build.yml takes the text of the release from this section
    section = re.search(rf"^### v{re.escape(version)}[ \t]*\r?\n(.*?)(?=^##|\Z)", read("README.md"), re.M | re.S)
    if section is None or not re.search(r"^- \S", section.group(1), re.M):
        problems.append(f"README.md: the changelog has no entries under '### v{version}'")

    if tag is not None:
        # A suffix marks a test version of the same release: v1.9.0-beta1
        match = re.fullmatch(r"v(\d+\.\d+\.\d+)(-[0-9A-Za-z.]+)?", tag)
        if match is None:
            problems.append(f"The tag '{tag}' is not a version like v1.9.0 or v1.9.0-beta1")
        elif match.group(1) != version:
            problems.append(f"The tag '{tag}' does not fit version {version} in {NEXT_BUILD[0][0]}")

    published = {}
    compare(PUBLISHED + SCANNED, published, problems)
    if "V" in published and numbers(published["V"]) > numbers(version):
        problems.append(f"Version {published['V']} is published already, but the next build would be {version}")
    return problems


def read_checksums(path):
    checksums = {}
    for line in Path(path).read_text(encoding="utf-8-sig").splitlines():
        match = re.fullmatch(r"([0-9a-fA-F]{64})[ \t]+\*?(\S+)", line.strip())
        if match:
            checksums[match.group(2)] = match.group(1).lower()
    return checksums


def published(version, checksum_file):
    checksums = read_checksums(checksum_file)
    missing = [name for name in ("ClipTyper-Setup.exe", "ClipTyper-Portable.exe") if name not in checksums]
    if missing:
        return [f"{checksum_file}: no checksum for {name}" for name in missing]

    problems = replace(PUBLISHED, {
        "V": version,
        "S": checksums["ClipTyper-Setup.exe"],
        "P": checksums["ClipTyper-Portable.exe"],
    })
    today = datetime.date.today().isoformat()
    write(SITEMAP, re.sub(r"<lastmod>[^<]*</lastmod>", f"<lastmod>{today}</lastmod>", read(SITEMAP)))
    return problems


def version_argument(text):
    if not re.fullmatch(PARTS["V"], text):
        raise argparse.ArgumentTypeError("a version looks like 1.9.0")
    return text


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("show")
    commands.add_parser("check").add_argument("--tag")
    commands.add_parser("set").add_argument("version", type=version_argument)
    after = commands.add_parser("published")
    after.add_argument("version", type=version_argument)
    after.add_argument("checksums", help="SHA256SUMS.txt of the release")
    arguments = parser.parse_args()

    problems = []
    if arguments.command == "show":
        version = next_version(problems)
        if version is not None:
            print(version)
    elif arguments.command == "check":
        problems = check(arguments.tag)
        if not problems:
            print("Versions and checksums fit together.")
    elif arguments.command == "set":
        problems = replace(NEXT_BUILD, {"V": arguments.version})
        print(f"The next build is {arguments.version}. The changelog in README.md needs '### v{arguments.version}'.")
    elif arguments.command == "published":
        problems = published(arguments.version, arguments.checksums)
        print("Scan the new files on VirusTotal and enter the results in README.md, SECURITY.md and docs/index.html.")
        print("'check' lists the places that are still missing.")

    for problem in problems:
        print(f"ERROR {problem}", file=sys.stderr)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
