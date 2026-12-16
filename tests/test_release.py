from __future__ import annotations

from contextlib import ExitStack
import io
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from zipfile import ZipFile

from scripts import release


class GameConfigTests(unittest.TestCase):
    def test_preserves_order_and_resolves_paths_relative_to_config(self) -> None:
        with TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "game with spaces").mkdir()
            config = root / "release.json"
            config.write_text(json.dumps({"games": ["game with spaces", str(root), "~"]}), encoding="utf-8")
            self.assertEqual(release.load_games(config), [root / "game with spaces", root, Path.home().resolve()])

    def test_rejects_invalid_config_before_preparing_a_release(self) -> None:
        invalid: tuple[object, ...] = (
            [], {}, {"games": []}, {"games": {}}, {"games": ["."], "unknown": True},
            {"games": [None]}, {"games": [True]}, {"games": [42]},
            {"games": [{"directory": "."}]}, {"games": [""]}, {"games": [" "]},
            {"games": ["missing"]}, {"games": ["release.json"]},
        )
        with TemporaryDirectory() as directory:
            config = Path(directory) / "release.json"
            for document in invalid:
                with self.subTest(document=document):
                    config.write_text(json.dumps(document), encoding="utf-8")
                    with self.assertRaises(ValueError):
                        release.load_games(config)
            for contents in (None, "{invalid"):
                with self.subTest(contents=contents):
                    if contents is None:
                        config.unlink()
                    else:
                        config.write_text(contents, encoding="utf-8")
                    with (
                        patch.object(release, "DEFAULT_CONFIG", config),
                        patch("sys.argv", ["release.py", "--prepare-only"]),
                        patch("sys.stderr", new_callable=io.StringIO),
                        patch.object(release, "release") as publish,
                    ):
                        self.assertEqual(release.main(), 1)
                        publish.assert_not_called()

    def test_cli_uses_default_config_or_explicit_games(self) -> None:
        with TemporaryDirectory() as directory:
            root = Path(directory)
            config = root / "release.json"
            config.write_text(json.dumps({"games": ["."]}), encoding="utf-8")
            for arguments in ([], ["--config", str(config)], ["--game", str(root)]):
                with (
                    self.subTest(arguments=arguments),
                    patch.object(release, "DEFAULT_CONFIG", config),
                    patch("sys.argv", ["release.py", "--prepare-only", *arguments]),
                    patch.object(release, "release") as publish,
                ):
                    self.assertEqual(release.main(), 0)
                    publish.assert_called_once_with([root], True)
            with (
                patch("sys.argv", ["release.py", "--config", str(config), "--game", str(root)]),
                patch("sys.stderr", new_callable=io.StringIO),
                self.assertRaises(SystemExit) as error,
            ):
                release.main()
            self.assertEqual(error.exception.code, 2)


class PackageManifestTests(unittest.TestCase):
    def test_reads_destinations_and_sources_from_the_project(self) -> None:
        entries = [{"Destination": "docs/guide.md", "FullPath": "/source/guide.md"}]
        with patch.object(release, "query_project", return_value=json.dumps({"Items": {"PackageContent": entries}})):
            self.assertEqual(release.package_content(Path("/game")), {"docs/guide.md": Path("/source/guide.md")})

    def test_rejects_missing_invalid_duplicate_or_unsafe_destinations(self) -> None:
        invalid: tuple[object, ...] = (
            [], [None], [{}], [{"Destination": 42, "FullPath": "/source/file"}],
            [{"Destination": "README.md", "FullPath": None}],
            *([{"Destination": name, "FullPath": "/source/file"}] for name in (
                "", "/absolute", "../outside", "docs/../outside", "docs/./guide", "docs//guide",
                "docs\\guide.md", "C:/file", "Assembly-CSharp.dll",
            )),
            [{"Destination": name, "FullPath": "/source/file"} for name in ("README.md", "readme.md")],
        )
        for entries in invalid:
            with (
                self.subTest(entries=entries),
                patch.object(release, "query_project", return_value=json.dumps({"Items": {"PackageContent": entries}})),
                self.assertRaises(ValueError),
            ):
                release.package_content(Path("/game"))


class PackageTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        patcher = patch.object(release, "ROOT", self.root)
        patcher.start()
        self.addCleanup(patcher.stop)
        sources = {
            "mod/ModInfo.xml": b'<xml><Name value="Waila" /><Version value="@VERSION@" /></xml>',
            "README_PLAYER.md": b"[Configuration](docs/configuration.md) [License](LICENSE)\n",
            "LICENSE": b"License text\n",
            "mod/Config/Localization.csv": b"Key,english\nname,Name\n",
            "docs/configuration.md": b"[Back](../README.md)\n",
        }
        for name, content in sources.items():
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(content)
        self.content = {
            "ModInfo.xml": self.root / "mod/ModInfo.xml",
            "README.md": self.root / "README_PLAYER.md",
            "LICENSE": self.root / "LICENSE",
            "Config/Localization.csv": self.root / "mod/Config/Localization.csv",
            "Config/Localization.txt": self.root / "mod/Config/Localization.csv",
            "docs/configuration.md": self.root / "docs/configuration.md",
        }
        self.files = {f"Waila/{destination}": source.read_bytes() for destination, source in self.content.items()}
        self.files["Waila/ModInfo.xml"] = self.files["Waila/ModInfo.xml"].replace(b"@VERSION@", b"1.2.3")
        self.files["Waila/Waila.dll"] = b"tested DLL"

    def verify(self, replacements: dict[str, bytes | None]) -> None:
        package = self.root / "Waila.zip"
        files: dict[str, bytes | None] = {**self.files, **replacements}
        with ZipFile(package, "w") as archive:
            for name, content in files.items():
                if content is not None:
                    archive.writestr(name, content)
        release.verify_package(package, "1.2.3", b"tested DLL", "Waila.dll", self.content)

    def test_accepts_the_checked_dll_and_current_release_assets(self) -> None:
        self.verify({})

    def test_rejects_wrong_version_changed_dll_missing_or_stale_assets(self) -> None:
        invalid: tuple[dict[str, bytes | None], ...] = (
            {"Waila/ModInfo.xml": b'<xml><Version value="0.0.0" /></xml>'},
            {"Waila/ModInfo.xml": b"<xml />"},
            {"Waila/ModInfo.xml": b'<xml><Name value="Other" /><Version value="1.2.3" /></xml>'},
            {"Waila/Waila.dll": b"different DLL"},
            {"Waila/README.md": b"Repository README"},
            {"Waila/LICENSE": None},
            {"Waila/Config/Localization.txt": b"old catalogue"},
            {"Waila/docs/configuration.md": b"old guide"},
            {"Waila/docs/configuration.md": None},
            {"Waila/Assembly-CSharp.dll": b"game DLL"},
            {"Waila/extra.exe": b"unexpected executable"},
            {"Waila/readme.md": b"case-colliding file"},
            {"Other/file.txt": b"unexpected root"},
            {"Waila/../outside.txt": b"outside the mod folder"},
            {"Waila/..\\outside.txt": b"Windows path traversal"},
        )
        for replacements in invalid:
            with self.subTest(replacements=replacements), self.assertRaises(ValueError):
                self.verify(replacements)

    def test_rejects_broken_links_even_when_documentation_matches_its_source(self) -> None:
        guide = b"[Missing page](missing.md)\n"
        self.content["README.md"].write_bytes(guide)
        with self.assertRaisesRegex(ValueError, "Broken packaged documentation link"):
            self.verify({"Waila/README.md": guide})


class PrepareTests(unittest.TestCase):
    def test_description_failure_prevents_building(self) -> None:
        with (
            patch.object(release, "generate_descriptions", side_effect=ValueError("Invalid description")),
            patch.object(release, "build") as build,
            self.assertRaisesRegex(ValueError, "Invalid description"),
        ):
            release.prepare([Path("/game")], "0.3.0")
        build.assert_not_called()

    def test_validates_one_production_dll_and_both_ui_representations_before_packaging(self) -> None:
        with TemporaryDirectory() as directory:
            root = Path(directory)
            assembly = root / "Waila.dll"
            assembly.write_bytes(b"production DLL")
            runner = root / "Waila.Tests.dll"
            package = root / "Waila.zip"
            games = [root / "vanilla26", root / "modern", root / "ul"]

            def property_value(name: str, project: Path, game: Path) -> str:
                if name == "PackagePath":
                    return str(package)
                if name == "TargetPath":
                    return str(assembly if project == release.PROJECT else runner)
                raise AssertionError(f"Unexpected property: {name}")

            with (
                patch.object(release, "generate_descriptions"),
                patch.object(release, "build") as build,
                patch.object(release, "run") as run,
                patch.object(release, "property_value", side_effect=property_value),
                patch.object(release, "package_content", return_value={}),
                patch.object(release, "verify_package") as verify,
            ):
                self.assertEqual(release.prepare(games, "1.2.3"), package)
                self.assertEqual([call.args[1] for call in build.call_args_list if call.args[0] == release.PROJECT], [*games, games[0]])
                build.assert_any_call(release.TEST_PROJECT, games[0], "-p:DefineConstants=MODERN_UI_ATTRIBUTES")
                self.assertEqual(run.call_args_list[0].args, ("dotnet", str(runner), str(assembly), *(str(game) for game in games)))
                self.assertEqual(run.call_args_list[1].args, ("dotnet", str(runner)))
                self.assertEqual(build.call_args_list[-1].args, (release.PROJECT, games[0], "-t:PackageModlet"))
                verify.assert_called_once_with(package, "1.2.3", b"production DLL", "Waila.dll", {})

    def test_changed_production_dll_stops_packaging(self) -> None:
        with TemporaryDirectory() as directory:
            assembly = Path(directory) / "Waila.dll"
            assembly.write_bytes(b"production DLL")
            with (
                patch.object(release, "generate_descriptions"),
                patch.object(release, "build") as build,
                patch.object(release, "property_value", return_value=str(assembly)),
                patch.object(release, "run", side_effect=lambda *args: assembly.write_bytes(b"changed DLL")),
                self.assertRaisesRegex(ValueError, "unchanged production DLL"),
            ):
                release.prepare([Path(directory)], "1.2.3")
            self.assertFalse(any("-t:PackageModlet" in call.args for call in build.call_args_list))


class GitTests(unittest.TestCase):
    def test_clean_tree_and_tag_checks_with_local_git_repositories(self) -> None:
        with TemporaryDirectory() as directory:
            root = Path(directory)
            working = root / "working"
            remote = root / "remote"
            working.mkdir()

            def git(*arguments: str) -> str:
                return subprocess.run(
                    ["git", *arguments], cwd=working, check=True, text=True,
                    stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                ).stdout.strip()

            git("init", "--quiet")
            git("-c", "user.name=Release test", "-c", "user.email=test@example.invalid", "commit", "--quiet", "--allow-empty", "-m", "Initial")
            git("init", "--bare", "--quiet", str(remote))
            commit = git("rev-parse", "HEAD")
            with patch.object(release, "ROOT", working):
                self.assertEqual(release.require_clean_tree(commit), commit)
                self.assertFalse(release.matching_tag_exists("v1.2.3", commit))
                git("-c", "user.name=Release test", "-c", "user.email=test@example.invalid", "tag", "-a", "v1.2.3", "-m", "Release")
                git("push", str(remote), "refs/tags/v1.2.3")
                self.assertTrue(release.matching_tag_exists("v1.2.3", commit))
                self.assertTrue(release.matching_tag_exists("v1.2.3", commit, str(remote)))
                with self.assertRaisesRegex(ValueError, "different commit"):
                    release.matching_tag_exists("v1.2.3", "other", str(remote))
                with self.assertRaisesRegex(ValueError, "HEAD changed"):
                    release.require_clean_tree("other")
                (working / "untracked.txt").write_text("unfinished", encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "Commit or stash"):
                    release.require_clean_tree()


class ReleaseTests(unittest.TestCase):
    def setUp(self) -> None:
        context = ExitStack()
        self.addCleanup(context.close)
        self.games = [Path("/game")]
        self.package = Path("/dist/Waila-1.2.3.zip")
        self.run = context.enter_context(patch.object(release, "run", return_value="owner/repo"))
        self.properties = context.enter_context(patch.object(
            release, "property_value", side_effect=lambda name, *_: "1.2.3" if name == "Version" else "Waila",
        ))
        self.prepare = context.enter_context(patch.object(release, "prepare", return_value=self.package))
        self.clean = context.enter_context(patch.object(release, "require_clean_tree", return_value="commit"))
        self.tags = context.enter_context(patch.object(release, "matching_tag_exists", return_value=False))

    def mutations(self) -> list[tuple[str, ...]]:
        return [call.args for call in self.run.call_args_list if call.args[:2] in (("git", "tag"), ("git", "push"), ("gh", "release"))]

    def test_prepare_only_does_not_use_git_or_github(self) -> None:
        release.release(self.games, prepare_only=True)
        self.prepare.assert_called_once_with(self.games, "1.2.3")
        self.run.assert_not_called()
        self.clean.assert_not_called()

    def test_requires_games_and_stable_version(self) -> None:
        with self.assertRaisesRegex(ValueError, "At least one"):
            release.release([], prepare_only=True)
        self.properties.side_effect = None
        for version in ("1.2", "v1.2.3", "1.2.3-beta", "01.2.3"):
            with self.subTest(version=version):
                self.properties.return_value = version
                with self.assertRaisesRegex(ValueError, "stable major.minor.patch"):
                    release.release(self.games, prepare_only=True)
        self.prepare.assert_not_called()

    def test_failed_preparation_or_changed_head_does_not_publish(self) -> None:
        self.prepare.side_effect = subprocess.CalledProcessError(1, ["dotnet", "checks"])
        with self.assertRaises(subprocess.CalledProcessError):
            release.release(self.games, prepare_only=False)
        self.assertEqual(self.mutations(), [])
        self.prepare.side_effect = None
        self.clean.side_effect = ["commit", ValueError("HEAD changed")]
        with self.assertRaisesRegex(ValueError, "HEAD changed"):
            release.release(self.games, prepare_only=False)
        self.assertEqual(self.mutations(), [])

    def test_publishes_only_the_verified_archive_under_the_matching_tag(self) -> None:
        release.release(self.games, prepare_only=False)
        self.assertEqual(self.mutations(), [
            ("git", "tag", "-a", "v1.2.3", "commit", "-m", "Waila 1.2.3"),
            ("git", "push", "owner/repo", "refs/tags/v1.2.3:refs/tags/v1.2.3"),
            ("gh", "release", "create", "v1.2.3", str(self.package), "--repo", "owner/repo", "--verify-tag", "--generate-notes", "--title", "Waila 1.2.3"),
        ])

    def test_matching_remote_tag_can_be_reused_after_a_failed_upload(self) -> None:
        self.tags.side_effect = [False, True]
        release.release(self.games, prepare_only=False)
        self.assertEqual([call[:3] for call in self.mutations()], [("gh", "release", "create")])


if __name__ == "__main__":
    unittest.main()
