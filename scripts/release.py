"""Build and check a universal release, then tag and publish it to origin."""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import posixpath
import re
import shlex
import subprocess
import sys
from xml.etree import ElementTree
from zipfile import BadZipFile, ZipFile

ROOT = Path(__file__).resolve().parent.parent
PROJECT = ROOT / "Waila.csproj"
TEST_PROJECT = ROOT / "tests/Waila.Tests.csproj"
CONFIGURATION = "Release"
DEFAULT_CONFIG = Path(__file__).with_name("release.json")
DESCRIPTION_FILTER = Path(__file__).with_name("descriptions.lua")


def github_repository_url(remote: str) -> str:
    match = re.fullmatch(
        r"(?:https?://github\.com/|ssh://git@github\.com/|git@github\.com:)"
        r"([\w.-]+/[\w.-]+?)(?:\.git)?/?",
        remote,
        flags=re.ASCII,
    )
    if match is None:
        raise ValueError(f"Expected a GitHub origin URL for description links, got {remote!r}.")
    return f"https://github.com/{match[1]}"


def generate_descriptions() -> None:
    """Render the player guide for each mod site before replacing either output."""
    source = ROOT / "README_PLAYER.md"
    if not source.read_text(encoding="utf-8").strip():
        raise ValueError(f"The player guide is empty: {source}")
    repository = github_repository_url(run("git", "remote", "get-url", "origin", capture=True))
    descriptions: list[tuple[Path, str]] = []
    for filename, writer in (("desc.nexus.txt", "bbcode"), ("desc.7dtd.txt", "gfm")):
        try:
            contents = run(
                "pandoc", str(source), "--from=gfm", f"--to={writer}", "--wrap=none",
                "--fail-if-warnings", f"--lua-filter={DESCRIPTION_FILTER}",
                f"--metadata=repository-url:{repository}", capture=True,
            )
        except FileNotFoundError as error:
            raise ValueError("Description generation requires Pandoc 3.8.3+ on PATH.") from error
        if not contents:
            raise ValueError(f"Pandoc produced an empty description for {filename}.")
        descriptions.append((ROOT / filename, contents + "\n"))
    for destination, contents in descriptions:
        destination.write_text(contents, encoding="utf-8")


def parse_game_directory(directory: str, relative_to: Path) -> Path:
    if not directory.strip():
        raise ValueError("Game directory must not be empty.")
    path = Path(directory).expanduser()
    if not path.is_absolute():
        path = relative_to / path
    path = path.resolve()
    if not path.is_dir():
        raise ValueError(f"Game directory does not exist: {path}")
    return path


def load_games(config: Path) -> list[Path]:
    config = config.expanduser().resolve()
    document: object = json.loads(config.read_text(encoding="utf-8"))
    if not isinstance(document, dict) or set(document) != {"games"}:
        raise ValueError(f"{config} must contain only a 'games' array.")
    entries: object = document["games"]
    if not isinstance(entries, list) or not entries:
        raise ValueError(f"{config}: 'games' must be a non-empty array.")
    games: list[Path] = []
    for index, directory in enumerate(entries):
        if not isinstance(directory, str):
            raise ValueError(f"{config}: games[{index}] must be a directory string.")
        try:
            games.append(parse_game_directory(directory, config.parent))
        except ValueError as error:
            raise ValueError(f"{config}: games[{index}]: {error}") from error
    return games


def run(*arguments: str, capture: bool = False) -> str:
    print("+ " + shlex.join(arguments), flush=True)
    result = subprocess.run(
        arguments, cwd=ROOT, check=True, text=True,
        stdout=subprocess.PIPE if capture else None,
    )
    return result.stdout.strip() if capture else ""


def query_project(query: str, project: Path, game: Path) -> str:
    return run(
        "dotnet", "msbuild", str(project), query,
        f"-p:Configuration={CONFIGURATION}", f"-p:GameDir={game}", capture=True,
    )


def property_value(name: str, project: Path, game: Path) -> str:
    value = query_project(f"-getProperty:{name}", project, game)
    if not value:
        raise ValueError(f"{project.name} has no {name} property.")
    return value


def build(project: Path, game: Path, *options: str) -> None:
    run("dotnet", "build", str(project), "-c", CONFIGURATION, f"-p:GameDir={game}", *options)


def package_content(game: Path) -> dict[str, Path]:
    document: object = json.loads(query_project("-getItem:PackageContent", PROJECT, game))
    items = document.get("Items") if isinstance(document, dict) else None
    entries = items.get("PackageContent") if isinstance(items, dict) else None
    if not isinstance(entries, list) or not entries:
        raise ValueError("The project must define its PackageContent files.")
    content: dict[str, Path] = {}
    destinations: set[str] = set()
    for entry in entries:
        if not isinstance(entry, dict):
            raise ValueError("PackageContent must contain file metadata objects.")
        destination = entry.get("Destination")
        source = entry.get("FullPath")
        if not isinstance(destination, str) or not isinstance(source, str) or not source:
            raise ValueError("PackageContent requires string Destination and FullPath metadata.")
        if ":" in destination or "\\" in destination or any(part in ("", ".", "..") for part in destination.split("/")):
            raise ValueError(f"Invalid package destination: {destination!r}")
        key = destination.casefold()
        if key in destinations or key.endswith(".dll"):
            raise ValueError(f"Duplicate package destination or bundled DLL: {destination!r}")
        destinations.add(key)
        content[destination] = Path(source)
    return content


def verify_package(package: Path, version: str, assembly: bytes, assembly_name: str, content: dict[str, Path]) -> None:
    root = Path(assembly_name).stem
    expected = {f"{root}/{destination}": source.read_bytes() for destination, source in content.items()}
    expected[f"{root}/{assembly_name}"] = assembly
    metadata_path = f"{root}/ModInfo.xml"
    metadata = ElementTree.fromstring(expected[metadata_path])
    metadata_version = metadata.find("Version")
    if metadata_version is None:
        raise ValueError("The mod metadata template must contain a Version element.")
    metadata_version.set("value", version)
    expected_metadata = ElementTree.canonicalize(ElementTree.tostring(metadata, encoding="unicode"), strip_text=True)
    with ZipFile(package) as archive:
        if archive.testzip() is not None:
            raise ValueError("The release archive is corrupt.")
        files = [entry for entry in archive.namelist() if not entry.endswith("/")]
        if len(files) != len(set(files)) or set(files) != expected.keys():
            raise ValueError("The archive must contain exactly the project's PackageContent and the checked DLL.")
        for destination, data in expected.items():
            actual = archive.read(destination)
            if destination == metadata_path:
                if ElementTree.canonicalize(actual.decode("utf-8-sig"), strip_text=True) != expected_metadata:
                    raise ValueError("Packaged ModInfo.xml does not match the template and project version.")
            elif actual != data:
                raise ValueError(f"Packaged {destination} differs from the checked DLL or source content.")
            if destination.endswith(".md"):
                for target in re.findall(r"\]\(([^)]+)\)", actual.decode("utf-8")):
                    path = target.split("#", 1)[0]
                    if not path or re.match(r"[a-zA-Z][a-zA-Z0-9+.-]*:", path):
                        continue
                    resolved = posixpath.normpath(posixpath.join(posixpath.dirname(destination), path))
                    if resolved not in expected:
                        raise ValueError(f"Broken packaged documentation link: {destination}: {target}")


def prepare(games: list[Path], version: str) -> Path:
    generate_descriptions()
    build(PROJECT, games[0])
    assembly_path = Path(property_value("TargetPath", PROJECT, games[0]))
    assembly = assembly_path.read_bytes()
    for index, game in enumerate(games[1:], start=1):
        output = ROOT / "artifacts/validation" / str(index)
        build(PROJECT, game, f"-p:OutputPath={output}/", f"-p:BaseIntermediateOutputPath={output / 'obj'}/")

    build(TEST_PROJECT, games[0])
    runner = property_value("TargetPath", TEST_PROJECT, games[0])
    run("dotnet", runner, str(assembly_path), *(str(game) for game in games))
    build(TEST_PROJECT, games[0], "-p:DefineConstants=MODERN_UI_ATTRIBUTES")
    run("dotnet", runner)
    if assembly_path.read_bytes() != assembly:
        raise ValueError("Validation must use the unchanged production DLL.")

    build(PROJECT, games[0], "-t:PackageModlet")
    package = Path(property_value("PackagePath", PROJECT, games[0]))
    verify_package(package, version, assembly, assembly_path.name, package_content(games[0]))
    return package


def require_clean_tree(expected_commit: str | None = None) -> str:
    if run("git", "status", "--porcelain=v1", "--untracked-files=all", capture=True):
        raise ValueError("Commit or stash all changes before publishing; use --prepare-only to check uncommitted work.")
    commit = run("git", "rev-parse", "HEAD", capture=True)
    if expected_commit is not None and commit != expected_commit:
        raise ValueError("HEAD changed while preparing the release.")
    return commit


def matching_tag_exists(tag: str, commit: str, remote: str | None = None) -> bool:
    reference = f"refs/tags/{tag}"
    if remote is None:
        if not run("git", "tag", "--list", tag, capture=True):
            return False
        tagged_commit = run("git", "rev-parse", f"{reference}^{{commit}}", capture=True)
    else:
        output = run("git", "ls-remote", "--tags", remote, reference, reference + "^{}", capture=True)
        if not output:
            return False
        references = [line.split() for line in output.splitlines()]
        tagged_commit = next((sha for sha, ref in references if ref == reference + "^{}"), references[0][0])
    if tagged_commit != commit:
        raise ValueError(f"{tag} already points to a different commit{' on origin' if remote else ''}.")
    return True


def release(games: list[Path], prepare_only: bool) -> None:
    if not games:
        raise ValueError("At least one game installation is required.")
    version = property_value("Version", PROJECT, games[0])
    if re.fullmatch(r"(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)", version) is None:
        raise ValueError(f"Expected a stable major.minor.patch version, got {version!r}.")
    if prepare_only:
        print(f"Prepared {prepare(games, version)}", flush=True)
        return

    commit = require_clean_tree()
    remote = run("git", "remote", "get-url", "--push", "origin", capture=True)
    repository = run("gh", "repo", "view", remote, "--json", "nameWithOwner", "--jq", ".nameWithOwner", capture=True)
    tag = f"v{version}"
    title = f"{property_value('AssemblyName', PROJECT, games[0])} {version}"
    package = prepare(games, version)
    require_clean_tree(commit)
    local_tag = matching_tag_exists(tag, commit)
    remote_tag = matching_tag_exists(tag, commit, remote)
    if not local_tag and not remote_tag:
        run("git", "tag", "-a", tag, commit, "-m", title)
    if not remote_tag:
        run("git", "push", remote, f"refs/tags/{tag}:refs/tags/{tag}")
    run(
        "gh", "release", "create", tag, str(package), "--repo", repository,
        "--verify-tag", "--generate-notes", "--title", title,
    )


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group()
    source.add_argument(
        "--config", type=Path, default=DEFAULT_CONFIG,
        help="Game installation JSON file (default: release.json beside this script).",
    )
    source.add_argument(
        "--game", action="append", metavar="DIRECTORY",
        help="Repeat for each installation; replaces the config's games. Put vanilla 2.6 first for universal releases.",
    )
    parser.add_argument(
        "--prepare-only", action="store_true",
        help="Build, check and package uncommitted work without GitHub access or tag changes.",
    )
    arguments = parser.parse_args()
    try:
        games = (
            [parse_game_directory(directory, Path.cwd()) for directory in arguments.game]
            if arguments.game else load_games(arguments.config)
        )
        release(games, arguments.prepare_only)
    except (OSError, ValueError, KeyError, BadZipFile, ElementTree.ParseError, subprocess.CalledProcessError) as error:
        print(f"Release failed: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
