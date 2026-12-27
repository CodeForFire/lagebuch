#!/usr/bin/env python3
"""Copies the CodeForFire brand files into a project, or checks that nobody edited them.

    python3 brand-sync.py            copy the files that brand.json lists
    python3 brand-sync.py --check    change nothing; exit 1 and name every file that differs

This file comes from https://github.com/CodeForFire/brand and stands alone, so that a project can
list it in its own brand.json. Paths there are relative to the folder brand.json is in:

    { "version": "v1.0.0", "commit": "<40 hex digits>",
      "files": [ { "from": "dist/avalonia/Scale.axaml", "to": "src/App/Theme/Scale.axaml" } ] }

"version" is the tag of the release that is fetched, and "commit" the commit it has to be. A commit
that is not that release is refused: GitHub would also serve one from somebody's fork. Exit code 2
means that nothing was compared or changed, and says why.
"""

import argparse
import contextlib
import io
import json
import os
import re
import shutil
import signal
import stat
import sys
import tarfile
from http.client import HTTPException
from pathlib import Path, PurePosixPath
from urllib.error import HTTPError
from urllib.request import urlopen

ARCHIVE = "https://codeload.github.com/CodeForFire/brand/tar.gz/refs/tags/{version}"
MAX_ARCHIVE_BYTES = 100 * 1024 * 1024
TIMEOUT_SECONDS = 60

# Git may check these out with CRLF on Windows, which is not an edit.
TEXT = {".axaml", ".xml", ".css", ".svg", ".txt", ".py", ".json"}


class SyncError(Exception):
    """Nothing can be synced; the message says why."""


def _read_config(path: Path) -> tuple[str, str, list[tuple[str, str]]]:
    try:
        config = json.loads(path.read_text(encoding="utf-8"))
        version, commit = config["version"], config["commit"]
        files = [(entry["from"], entry["to"]) for entry in config["files"]]
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SyncError(f"{path.name} cannot be used: {type(error).__name__}: {error}") from error
    if not isinstance(version, str) or not re.fullmatch(r"v[0-9]+\.[0-9]+\.[0-9]+", version):
        raise SyncError(f'{path.name}: "version" has to be the tag of a release, such as v1.0.0')
    if not isinstance(commit, str) or not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise SyncError(f'{path.name}: "commit" has to be a full commit hash of 40 hex digits')
    for name in (name for pair in files for name in pair):
        if not isinstance(name, str) or not name or "\\" in name or ".." in PurePosixPath(name).parts \
                or PurePosixPath(name).is_absolute():
            raise SyncError(f"{path.name}: {name!r} is not a plain relative path")
    return version, commit, [(PurePosixPath(source).as_posix(), target) for source, target in files]


def _from_folder(folder: Path, names: list[str]) -> dict[str, bytes]:
    return {name: (folder / name).read_bytes() for name in names if (folder / name).is_file()}


def _from_github(version: str, commit: str, names: list[str]) -> dict[str, bytes]:
    """The files of the release, if it is the commit asked for.

    Asking for the commit itself would not do: under this repository's address GitHub also serves
    commits that exist only in a fork or a pull request. Only this repository can have the tag.
    """
    try:
        with urlopen(ARCHIVE.format(version=version), timeout=TIMEOUT_SECONDS) as response:
            data = response.read(MAX_ARCHIVE_BYTES + 1)
        if len(data) > MAX_ARCHIVE_BYTES:
            raise SyncError("The brand archive is larger than expected")
        found = {}
        with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as archive:
            actual = archive.pax_headers.get("comment")  # git writes the commit there
            if actual != commit:
                raise SyncError(f"Release {version} of the brand is commit {actual or 'unknown'}, not {commit}")
            for member in archive:
                name = member.name.partition("/")[2]  # the archive has one folder at the top
                if name in names and member.isfile():
                    found[name] = archive.extractfile(member).read()
        return found
    except HTTPError as error:
        if error.code == 404:
            raise SyncError(f"CodeForFire/brand has no release {version}") from error
        raise SyncError(f"The brand files could not be downloaded: {error}") from error
    except (OSError, HTTPException, tarfile.TarError, EOFError) as error:
        raise SyncError(f"The brand files could not be downloaded: {error}") from error


def _targets(config: Path, files: list[tuple[str, str]]) -> dict[str, Path]:
    """Where each file goes. Refuses what could not be written, before anything is."""
    config = config.resolve()
    root, targets = config.parent, {}
    for _, name in files:
        target = (root / name).resolve()
        if not target.is_relative_to(root):  # a link inside the project can point out of it
            raise SyncError(f"{name} is outside the project")
        if target == config:
            raise SyncError(f"{name} is the configuration itself")
        if target.is_dir() or any(p.exists() and not p.is_dir() for p in target.parents):
            raise SyncError(f"{name} cannot be a file: there is a folder there, or a file above it")
        for other, taken in targets.items():
            if target == taken or target in taken.parents or taken in target.parents:
                raise SyncError(f"{name} and {other} cannot both be written")
        targets[name] = target
    return targets


@contextlib.contextmanager
def _ctrl_c_waits():
    """Holds Ctrl+C back for a moment, so that it cannot fall between a change and the note of it."""
    pressed = []
    before = signal.signal(signal.SIGINT, lambda *_: pressed.append(True))
    try:
        yield
    finally:
        signal.signal(signal.SIGINT, before)
        if pressed:
            signal.raise_signal(signal.SIGINT)


def _write(contents: dict[Path, bytes]) -> None:
    """Writes every file or, if one fails, puts everything back as it was."""
    taken = {path for target in contents for path in (target, *target.parents)}
    folders: list[Path] = []
    staged: dict[Path, Path] = {}
    before: dict[Path, bytes | None] = {}
    try:
        for target, data in contents.items():
            for folder in reversed([p for p in target.parents if not p.exists()]):
                folder.mkdir()
                folders.append(folder)
            temporary = target.with_name(f".{target.name}.brand-sync")
            while temporary in taken:
                temporary = temporary.with_name(f"{temporary.name}_")
            with temporary.open("xb") as file:  # "x" refuses a file or link that is already there
                staged[target] = temporary
                file.write(data)
            if target.exists():
                shutil.copymode(target, staged[target])
        for target, temporary in staged.items():
            old = target.read_bytes() if target.exists() else None
            os.replace(temporary, target)
            before[target] = old
    except BaseException as error:
        failed = _undo(folders, staged, before)
        if failed:
            raise SyncError(f"The files could not be written: {error}. Not everything could be put back; look at "
                            f"these with git before you go on: {'; '.join(failed)}") from error
        if not isinstance(error, OSError):
            raise
        raise SyncError(f"The files could not be written, so nothing was changed: {error}") from error


def _delete(path: Path) -> None:
    if path.exists():
        path.chmod(stat.S_IRUSR | stat.S_IWUSR)  # it has its target's mode, and Windows keeps read-only files
    path.unlink(missing_ok=True)


def _undo(folders: list[Path], staged: dict[Path, Path], before: dict[Path, bytes | None]) -> list[str]:
    """Puts back whatever it can, and says what it could not."""
    failed, leftovers = [], dict(staged)
    for target, old in before.items():
        try:
            if old is None:
                target.unlink()
            else:  # by way of the temporary file again: the target itself may be read-only
                with staged[target].open("xb") as file:
                    file.write(old)
                shutil.copymode(target, staged[target])
                os.replace(staged[target], target)
        except OSError as error:
            failed.append(f"{target} ({error})")
            del leftovers[target]  # may hold the only copy of the old content
    for remove, paths in ((_delete, leftovers.values()), (Path.rmdir, reversed(folders))):
        for path in paths:
            try:
                remove(path)
            except OSError as error:
                failed.append(f"{path} ({error})")
    return failed


def _same(source: str, ours: bytes, theirs: bytes) -> bool:
    if PurePosixPath(source).suffix in TEXT:
        return ours.replace(b"\r\n", b"\n") == theirs.replace(b"\r\n", b"\n")
    return ours == theirs


def main(arguments: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Copy the CodeForFire brand files into a project, or check them.")
    parser.add_argument("--check", action="store_true", help="change nothing; exit 1 if a file differs")
    parser.add_argument("--config", type=Path, default=Path("brand.json"), help="default: brand.json")
    parser.add_argument("--source", type=Path, help="a local copy of the brand repository, instead of GitHub")
    options = parser.parse_args(arguments)

    try:
        version, commit, files = _read_config(options.config)
        targets = _targets(options.config, files)
        names = [source for source, _ in files]
        brand = _from_folder(options.source, names) if options.source else _from_github(version, commit, names)
        missing = [name for name in names if name not in brand]
        if missing:
            raise SyncError(f"The brand repository has no {', '.join(missing)} in this release")
        if not options.check:
            with _ctrl_c_waits():
                _write({targets[name]: brand[source] for source, name in files})
            return 0
        different = [name for source, name in files
                     if not targets[name].is_file() or not _same(source, targets[name].read_bytes(), brand[source])]
    except SyncError as error:
        print(error, file=sys.stderr)
        return 2
    except OSError as error:
        print(f"A file could not be read: {error}", file=sys.stderr)
        return 2

    for name in different:
        print(f"{name} differs from the CodeForFire brand", file=sys.stderr)
    if different:
        print("Do not edit these files here: change them in CodeForFire/brand, or run this script "
              "without --check to restore them.", file=sys.stderr)
    return 1 if different else 0


if __name__ == "__main__":
    sys.exit(main())
