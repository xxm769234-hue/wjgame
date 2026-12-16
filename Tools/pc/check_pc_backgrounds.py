import re
import tempfile
import unittest
from pathlib import Path

from prepare_windows_release import ROOT, background_texture_metadata, optimize_texture_metadata


STANDALONE = re.compile(r"^  - serializedVersion: \d+\n    buildTarget: Standalone\n.*?(?=^  - serializedVersion:|^  [A-Za-z]|\Z)", re.M | re.S)


class BackgroundImportChecks(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.backgrounds = background_texture_metadata(ROOT)

    def test_resource_dependencies(self):
        self.assertEqual(len(self.backgrounds), 959)
        self.assertTrue(any("BattleBackground/Frames" in path.as_posix() for path in self.backgrounds))
        self.assertTrue(any("DemoBackground/Frames" in path.as_posix() for path in self.backgrounds))
        self.assertEqual(len({path.parent for path in self.backgrounds}), 12)

    def test_preserves_every_background_and_other_platforms(self):
        with tempfile.TemporaryDirectory() as folder:
            target = Path(folder) / "frame.png.meta"
            for path in sorted(self.backgrounds):
                with self.subTest(frame=path.name):
                    source = path.read_text(encoding="utf-8-sig")
                    target.write_text(source, encoding="utf-8")
                    self.assertTrue(optimize_texture_metadata(target, background_frame=True))
                    actual = target.read_text(encoding="utf-8")
                    platform = STANDALONE.search(actual).group()
                    maximum = re.search(r"^  maxTextureSize: (\d+)$", source, re.M).group(1)
                    self.assertIn("maxTextureSize: " + maximum + "\n", platform)
                    self.assertIn("textureFormat: 25\n", platform)
                    self.assertIn("compressionQuality: 100\n", platform)
                    self.assertIn("crunchedCompression: 0\n", platform)
                    self.assertEqual(STANDALONE.sub("", source), STANDALONE.sub("", actual))
                    optimize_texture_metadata(target, background_frame=True)
                    self.assertEqual(actual, target.read_text(encoding="utf-8"))

    def test_character_animation_stays_small(self):
        with tempfile.TemporaryDirectory() as folder:
            target = Path(folder) / "AnimationLibrary/Character/Frames/frame.png.meta"
            target.parent.mkdir(parents=True)
            target.write_text(next(iter(self.backgrounds)).read_text(encoding="utf-8-sig"), encoding="utf-8")
            optimize_texture_metadata(target)
            self.assertIn("maxTextureSize: 512\n", STANDALONE.search(target.read_text(encoding="utf-8")).group())


if __name__ == "__main__":
    unittest.main(verbosity=2)
