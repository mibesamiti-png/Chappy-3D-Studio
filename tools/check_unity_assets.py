"""Catch malformed or absent Unity metadata before the Editor silently ignores a script."""
from pathlib import Path
import re


def validate(root: Path) -> int:
    assets = [root, *(p for p in root.rglob("*") if p.suffix != ".meta")]
    guids: dict[str, Path] = {}
    for asset in assets:
        meta = Path(str(asset) + ".meta")
        if not meta.is_file():
            raise ValueError(f"Missing metadata: {meta}")
        content = meta.read_text(encoding="utf-8-sig")
        lines = [line for line in content.splitlines() if line.startswith("guid:")]
        if len(lines) != 1 or not re.fullmatch(r"guid: [0-9a-f]{32}", lines[0]):
            raise ValueError(f"Malformed GUID: {meta}")
        guid = lines[0][6:]
        if guid in guids:
            raise ValueError(f"Duplicate GUID: {meta} and {guids[guid]}")
        guids[guid] = meta
        if asset.suffix == ".cs" and not re.search(r"^MonoImporter:\s*$", content, re.M):
            raise ValueError(f"Missing MonoImporter metadata: {meta}")
    for meta in root.rglob("*.meta"):
        if not Path(str(meta)[:-5]).exists():
            raise ValueError(f"Orphan metadata: {meta}")
    return len(guids)


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1] / "unity" / "Assets" / "ChappyStudio"
    print(f"STUDIO_ASSET_METADATA_PASS {validate(root)} assets")
