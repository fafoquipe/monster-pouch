"""Install the two pinned Argos translation models from a download cache or their official URLs."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import tempfile
from urllib.request import urlretrieve
from zipfile import ZipFile

MODELS = (
    ("es-en", "translate-es_en-1_9", "translate-es_en-1_9", "c54df2b62fceaf54a3ce5d97db6bf56efd7940063329f6778f4212d2acb370d4",
     ("bpe.model", "model/config.json", "model/model.bin", "model/shared_vocabulary.json")),
    ("en-es", "translate-en_es-1_0", "en_es", "d698d0ef87ad70d5d184b7fa6965905bf4368f09a2bb9ffb165a79bac96af0c4",
     ("sentencepiece.model", "model/model.bin", "model/shared_vocabulary.txt")),
)

if __name__ == "__main__":
    args = argparse.ArgumentParser()
    args.add_argument("--cache", type=Path)
    cache = args.parse_args().cache
    root = Path(__file__).resolve().parent / ".models"
    root.mkdir(exist_ok=True)
    for pair, stem, prefix, checksum, members in MODELS:
        destination = root / pair
        if (destination / "source.sha256").is_file() and (destination / "source.sha256").read_text() == checksum:
            continue
        with tempfile.TemporaryDirectory(dir=root) as work:
            work = Path(work)
            archive = (cache or work) / (stem + ".argosmodel")
            if not archive.is_file():
                archive = work / (stem + ".argosmodel")
                urlretrieve("https://argos-net.com/v1/" + archive.name, archive)
            with archive.open("rb") as file:
                if hashlib.file_digest(file, "sha256").hexdigest() != checksum:
                    raise ValueError("Model checksum mismatch: " + pair)
            stage = work / pair
            with ZipFile(archive) as package:
                for member in (*members, "metadata.json", "README.md"):
                    target = stage / member
                    target.parent.mkdir(parents=True, exist_ok=True)
                    with package.open(prefix + "/" + member) as source, target.open("wb") as out:
                        shutil.copyfileobj(source, out)
            (stage / "source.sha256").write_text(checksum)
            os.rename(stage, destination)
