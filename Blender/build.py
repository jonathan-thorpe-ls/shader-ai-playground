"""Build model files from recipes.

    blender --background --factory-startup --python-exit-code 1 --python Blender/build.py
    blender --background --factory-startup --python-exit-code 1 --python Blender/build.py -- --only blob

Every output is a build product of its recipe: change the recipe and rebuild
rather than editing the file.
"""

import argparse
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPOSITORY = HERE.parent
sys.path.insert(0, str(HERE))

from recipes import blob, coral, shell, tentacle  # noqa: E402

UNITY = REPOSITORY / "ReactiveGeometry"
MODELS = UNITY / "Assets" / "Models"
FIXTURES = UNITY / "Packages" / "com.sonosthesia.modelimporter" / "Tests" / "EditMode" / "Fixtures"

# name -> (builder, output path, parameters)
TARGETS = {
    "blob": (blob.build, MODELS / "Blob.rglb", dict(subdivisions=5)),
    "fixture_blob": (blob.build, FIXTURES / "FixtureBlob.rglb", dict(subdivisions=3, name="FixtureBlob")),
    "coral": (coral.build, MODELS / "Coral.rglb", dict()),
    "fixture_coral": (coral.build, FIXTURES / "FixtureCoral.rglb",
                      dict(name="FixtureCoral", branches=2, twigs=False, voxel=0.06)),
    "tentacle": (tentacle.build, MODELS / "Tentacle.rglb", dict()),
    "fixture_tentacle": (tentacle.build, FIXTURES / "FixtureTentacle.rglb",
                         dict(name="FixtureTentacle", rings=13, around=8, bones=6)),
    # Matches the procedural line tube of the Unity parity test: 16 segments
    # along, 12 around, length 4, radius 0.3.
    "fixture_tube": (tentacle.build, FIXTURES / "FixtureTube.rglb",
                     dict(name="FixtureTube", straight=True, length=4.0, rings=17, around=12, bones=16,
                          base_radius=0.3, blend=0.004)),
    "tentacle_animated": (tentacle.build, MODELS / "AnimatedTentacle.rglb",
                          dict(name="AnimatedTentacle", animated=True)),
    "fixture_animated": (tentacle.build, FIXTURES / "FixtureAnimated.rglb",
                         dict(name="FixtureAnimated", rings=13, around=8, bones=6, animated=True)),
    "shell": (shell.build, MODELS / "Shell.rglb", dict()),
    # Six plates of a coarse sphere: small enough to check by hand.
    "fixture_shell": (shell.build, FIXTURES / "FixtureShell.rglb",
                      dict(name="FixtureShell", subdivisions=3, plates=6, thickness=0.1, gap=0.05)),
}


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--only", nargs="*", choices=sorted(TARGETS), help="Build only these targets.")
    names = parser.parse_args(arguments).only or sorted(TARGETS)
    for name in names:
        builder, path, parameters = TARGETS[name]
        manifest = builder(path, **parameters)
        print(f"built {name}: {path.relative_to(REPOSITORY)} {manifest}")


main()
