"""Translate one author-entered name. All inference stays on the editor machine."""
import json
import sys
from pathlib import Path

import ctranslate2


def translate(text, source, target):
    directory = Path(__file__).resolve().parent / ".models" / f"{source}-{target}"
    if (source, target) == ("es", "en"):
        from sacremoses import MosesDetokenizer, MosesPunctNormalizer, MosesTokenizer
        from subword_nmt.apply_bpe import BPE

        tokens = MosesTokenizer(lang=source).tokenize(MosesPunctNormalizer(lang=source).normalize(text))
        with (directory / "bpe.model").open(encoding="utf-8") as codes:
            tokens = BPE(codes).segment_tokens(tokens)
        detokenizer = MosesDetokenizer(lang=target)

        def decode(pieces):
            return detokenizer.detokenize(" ".join(pieces).replace("@@ ", "").split())
    elif (source, target) == ("en", "es"):
        from sentencepiece import SentencePieceProcessor

        processor = SentencePieceProcessor(model_file=str(directory / "sentencepiece.model"))
        tokens = processor.encode(text, out_type=str)
        decode = processor.decode_pieces
    else:
        raise ValueError("Unsupported language pair")
    engine = ctranslate2.Translator(str(directory / "model"), device="cpu", inter_threads=1, intra_threads=2)
    translated = engine.translate_batch([tokens], beam_size=4, max_decoding_length=96)[0].hypotheses[0]
    return decode(translated).strip()


if __name__ == "__main__":
    try:
        raw = sys.stdin.buffer.read(4097)
        if len(raw) > 4096 or len(sys.argv) != 3:
            raise ValueError("Invalid request")
        name = raw.decode("utf-8-sig").strip()
        if not name or len(name) > 200 or any(ord(char) < 32 for char in name):
            raise ValueError("Invalid name")
        value = translate(name, *sys.argv[1:])
        if not value:
            raise ValueError("No translation")
        print(json.dumps({"translatedText": value}, ensure_ascii=True))
    except (ValueError, OSError, RuntimeError, ImportError) as error:
        print("Local translation unavailable: " + type(error).__name__, file=sys.stderr)
        sys.exit(1)
