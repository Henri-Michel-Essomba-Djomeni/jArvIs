#!/usr/bin/env python3
"""Convertit un PDF du dossier jArvIs en Markdown, un fichier par chapitre.

Le dossier est exporté depuis Chromium : les titres sont dans une police à empattements
plus grande, les tableaux sont sans bordures et les exemples de code utilisent une police
à chasse fixe. Ce script reconstruit titres, paragraphes, listes, tableaux et blocs de
code à partir des coordonnées et des polices des fragments de texte.

Usage :
    python docs/outils/pdf_vers_markdown.py --pdf <fichier.pdf> --out docs/dossier
    python docs/outils/pdf_vers_markdown.py --pdf <fichier.pdf> --out docs/dossier/v1.1 \
        --collection "Dossier v1.1"

Dépendance : pymupdf (`python -m pip install pymupdf`).

Le script ne copie jamais le PDF : seuls les fichiers Markdown sont écrits.
"""

from __future__ import annotations

import argparse
import re
import unicodedata
from collections import Counter
from dataclasses import dataclass, field, replace
from pathlib import Path

import pymupdf

# Seuils de taille de police relevés dans les exports du dossier.
TITLE_SIZE = 20.0  # titre du document et bandeaux « Partie N »
CHAPTER_SIZE = 15.0  # titres « 10. Moteur ... » et « Annexe A : ... »
SECTION_SIZE = 13.0  # titres « 10.3 Algorithme du score »
MIN_BODY_SIZE = 7.0  # en dessous : en-tête et pied de page
BODY_MIN, BODY_MAX = 11.5, 12.3  # taille du texte courant

CHAPTER_RE = re.compile(r"^(?:\d+\.\s|Annexe\s+[A-Z]\s*[:.]|Annexes\b)")
NUMBERED_RE = re.compile(r"^(?:\d+(?:\.\d+)*\.?\s|Annexe\s+[A-Z])")
PART_RE = re.compile(r"^Partie\s+\d")
LIST_RE = re.compile(r"^(?:\d+\.\s|[-–—•]\s)")
SENTENCE_END = re.compile(r"[.;:!?»)]$")

PUNCT_FIXES = [
    (re.compile(r"\s+([,.;:!?»])"), r"\1"),
    (re.compile(r"«\s+"), "«\u00a0"),
    (re.compile(r"«(?=\S)"), "«\u00a0"),
    (re.compile(r"(?<=[A-Za-zÀ-ÿ0-9])»"), "\u00a0»"),
    (re.compile(r"\(\s+"), "("),
    (re.compile(r"\s+\)"), ")"),
    (re.compile(r"[ \t]{2,}"), " "),
]


@dataclass
class Line:
    page: int
    x0: float
    x1: float
    y0: float
    y1: float
    size: float
    text: str
    raw: str
    mono: float
    bold: bool

    @property
    def is_heading(self) -> bool:
        return self.size >= SECTION_SIZE

    @property
    def is_code(self) -> bool:
        return self.mono >= 0.9 and self.size <= 12.4 and bool(self.raw.strip())

    @property
    def ends_sentence(self) -> bool:
        return ends_sentence(self.text)


@dataclass
class Block:
    kind: str  # h1, h2, p, list, code, table, quote
    text: str = ""
    rows: list[list[str]] = field(default_factory=list)


def clean(text: str) -> str:
    text = text.replace("\u00ad", "")
    text = re.sub(r"\s+", " ", text).strip()
    for pattern, repl in PUNCT_FIXES:
        text = pattern.sub(repl, text)
    return text.strip()


def slugify(title: str, max_length: int = 72) -> str:
    text = re.sub(r"^(?:\d+\.\s+|Annexe\s+[A-Z]\s*[:.]\s*)", "", title)
    text = unicodedata.normalize("NFKD", text)
    text = "".join(c for c in text if not unicodedata.combining(c))
    text = text.lower().replace("'", "-").replace("’", "-")
    text = re.sub(r"[^a-z0-9]+", "-", text).strip("-")
    if len(text) > max_length:
        cut = text[:max_length]
        text = cut[: cut.rfind("-")] if "-" in cut else cut
    return text or "chapitre"


def chapter_filename(title: str) -> str:
    match = re.match(r"^(\d+)\.\s", title)
    if match:
        return f"{int(match.group(1)):02d}-{slugify(title)}.md"
    letter = re.match(r"Annexe\s+([A-Z])", title)
    return f"annexe-{letter.group(1).lower() if letter else 'x'}-{slugify(title)}.md"


def build_rich(spans: list[dict]) -> str:
    """Texte d'une ligne avec `code en ligne` et **gras** d'après les polices."""
    chars: list[tuple[str, bool, bool]] = []
    for span in spans:
        mono = "Mono" in span["font"]
        bold = "Semib" in span["font"]
        chars.extend((char, mono, bold) for char in span["text"])
    out = ""
    index = 0
    while index < len(chars):
        mono, bold = chars[index][1], chars[index][2]
        end = index
        while end < len(chars) and chars[end][1] == mono and chars[end][2] == bold:
            end += 1
        segment = "".join(char for char, _, _ in chars[index:end])
        core = segment.strip()
        lead = segment[: len(segment) - len(segment.lstrip())]
        trail = segment[len(segment.rstrip()) :]
        if core and mono and any(char.isalnum() for char in core):
            core = f"`{core}`"
        if core and bold:
            core = f"**{core}**"
        out += lead + core + trail
        index = end
    return out


def read_lines(doc: pymupdf.Document) -> list[list[Line]]:
    pages: list[list[Line]] = []
    for pno, page in enumerate(doc):
        lines: list[Line] = []
        for block in page.get_text("dict")["blocks"]:
            if block["type"] != 0:
                continue
            for raw in block["lines"]:
                spans = [s for s in raw["spans"] if s["text"]]
                if not spans:
                    continue
                size = max(s["size"] for s in spans)
                if size < MIN_BODY_SIZE:
                    continue
                text = "".join(s["text"] for s in spans)
                if not text.strip():
                    continue
                weight = len(text) or 1
                mono = sum(len(s["text"]) for s in spans if "Mono" in s["font"]) / weight
                bold = any("Semib" in s["font"] for s in spans if s["text"].strip())
                rich = text if mono >= 0.9 else build_rich(spans)
                lines.append(
                    Line(
                        page=pno,
                        x0=raw["bbox"][0],
                        x1=raw["bbox"][2],
                        y0=raw["bbox"][1],
                        y1=raw["bbox"][3],
                        size=size,
                        text=clean(rich),
                        raw=text.rstrip(),
                        mono=mono,
                        bold=bold,
                    )
                )
        pages.append(sorted(lines, key=lambda line: (line.y0, line.x0)))
    return pages


def join_cell_lines(parts: list[str]) -> str:
    result = ""
    for part in parts:
        if not result:
            result = part
        elif result.endswith("-"):
            result += part
        else:
            result += " " + part
    return clean(result)


def cluster_columns(lines: list[Line], tolerance: float = 14.0) -> list[float]:
    starts: list[float] = []
    for x in sorted(line.x0 for line in lines):
        if not starts or x - starts[-1] > tolerance:
            starts.append(x)
    return starts


def build_table(region: pymupdf.Rect, lines: list[Line]) -> tuple[list[list[str]], list[Line], list[Line]]:
    """Reconstruit un tableau : (lignes, lignes de texte avant, lignes de texte après)."""
    inside = [line for line in lines if region.contains(pymupdf.Point((line.x0 + line.x1) / 2, (line.y0 + line.y1) / 2))]
    if not inside:
        return [], [], []
    headings = {line.text for line in inside if line.is_heading}
    columns = cluster_columns(inside)
    bands: list[list[Line]] = []
    for line in sorted(inside, key=lambda item: item.y0):
        if bands and line.y0 - max(item.y1 for item in bands[-1]) <= 6.0:
            bands[-1].append(line)
        else:
            bands.append([line])

    rows: list[list[str]] = []
    band_rows: list[tuple[list[Line], list[str]]] = []
    for band in bands:
        cells: list[list[str]] = [[] for _ in columns]
        for line in band:
            index = 0
            for position, start in enumerate(columns):
                if line.x0 >= start - 4.0:
                    index = position
            cells[index].append(line.raw.strip())
        row = [join_cell_lines(cell) for cell in cells]
        if any(row) and clean(" ".join(row)) not in headings:
            band_rows.append((band, row))

    def as_line(band: list[Line], row: list[str]) -> Line:
        first = band[0]
        return Line(
            page=first.page,
            x0=first.x0,
            x1=first.x1,
            y0=first.y0,
            y1=first.y1,
            size=first.size,
            text=clean(" ".join(cell for cell in row if cell)),
            raw=first.raw,
            mono=first.mono,
            bold=first.bold,
        )

    lead: list[Line] = []
    tail: list[Line] = []
    while band_rows and sum(1 for cell in band_rows[0][1] if cell) == 1:
        band, row = band_rows.pop(0)
        lead.append(as_line(band, row))
    while band_rows and sum(1 for cell in band_rows[-1][1] if cell) == 1:
        band, row = band_rows.pop()
        tail.insert(0, as_line(band, row))
    rows = [row for _, row in band_rows]
    return rows, lead, tail


def page_items(page: pymupdf.Page, lines: list[Line]) -> list[Block | Line]:
    """Mélange lignes et tableaux dans l'ordre de lecture de la page."""
    tables = page.find_tables().tables
    regions = [pymupdf.Rect(table.bbox) for table in tables]
    items: list[tuple[float, int, object]] = []
    for line in lines:
        centre = pymupdf.Point((line.x0 + line.x1) / 2, (line.y0 + line.y1) / 2)
        if not line.is_heading and any(region.contains(centre) for region in regions):
            continue  # le texte du tableau est reconstruit à part
        items.append((line.y0, 0, line))
    for region in regions:
        items.append((region.y0, 1, region))
    # Les titres passent avant un tableau dont le cadre commence au même niveau.
    items.sort(key=lambda item: (round(item[0] / 8.0), item[1]))

    blocks: list[Block | Line] = []
    for _, kind, payload in items:
        if kind == 0:
            blocks.append(payload)  # type: ignore[arg-type]
            continue
        rows, lead, tail = build_table(payload, lines)  # type: ignore[arg-type]
        blocks.extend(lead)
        if len(rows) >= 2:
            blocks.append(Block("table", rows=rows))
        blocks.extend(tail)
    return blocks


class Assembler:
    """Reconstruit des blocs Markdown à partir des lignes, page après page."""

    def __init__(self, margin: float) -> None:
        self.blocks: list[Block] = []
        self.margin = margin
        self.paragraph: list[Line] = []
        self.code: list[str] = []
        self.list_items: list[str] = []
        self.list_indent: float | None = None
        self.list_open = False

    def flush_paragraph(self) -> None:
        if self.paragraph:
            self.blocks.append(Block("p", text=join_lines([line.text for line in self.paragraph])))
            self.paragraph = []

    def flush_code(self) -> None:
        if self.code:
            self.blocks.append(Block("code", text="\n".join(self.code)))
            self.code = []

    def flush_list(self) -> None:
        if self.list_items:
            self.blocks.append(Block("list", text="\n".join(self.list_items)))
            self.list_items = []
            self.list_open = False
            self.list_indent = None

    def flush_all(self) -> None:
        self.flush_paragraph()
        self.flush_code()
        self.flush_list()

    def add_page(self, items: list[Block | Line]) -> None:
        for item in items:
            if isinstance(item, Block):
                self.flush_all()
                self.merge_table(item)
                continue
            self.add_line(item)
        if self.paragraph and self.paragraph[-1].ends_sentence:
            self.flush_paragraph()

    def merge_table(self, block: Block) -> None:
        previous = self.blocks[-1] if self.blocks else None
        if previous and previous.kind == "table" and previous.rows and block.rows:
            if header_key(previous.rows[0]) == header_key(block.rows[0]):
                previous.rows.extend(block.rows[1:])
                return
        self.blocks.append(block)

    def add_line(self, line: Line) -> None:
        if line.is_heading:
            level = "h1" if line.size >= CHAPTER_SIZE else "h2"
            last = self.blocks[-1] if self.blocks else None
            if (
                last is not None
                and last.kind == level
                and NUMBERED_RE.match(last.text)
                and not NUMBERED_RE.match(line.text)
            ):
                # Titre coupé sur deux lignes dans le PDF (la suite ne reprend pas de numéro).
                self.flush_all()
                last.text = join_lines([last.text, line.text])
                return
            self.flush_all()
            self.blocks.append(Block(level, text=line.text))
            return

        if line.is_code:
            if self.list_open and self.list_items and not ends_sentence(self.list_items[-1]):
                self.list_items[-1] = join_lines([self.list_items[-1], f"`{line.text}`"])
                return
            if self.paragraph and not self.paragraph[-1].ends_sentence:
                # Le code prolonge une phrase commencée : il reste en ligne.
                self.paragraph.append(replace(line, text=f"`{line.text}`"))
                return
            self.flush_paragraph()
            self.flush_list()
            self.code.append(line.raw)
            return
        self.flush_code()

        if self.starts_list_item(line):
            self.flush_paragraph()
            self.list_items.append(to_list_item(line.text))
            self.list_open = True
            self.list_indent = line.x0
            return
        if self.list_open and self.list_items:
            self.list_items[-1] = join_lines([self.list_items[-1], line.text])
            return
        self.flush_list()

        if self.paragraph and not continues_paragraph(self.paragraph[-1], line, min(item.x0 for item in self.paragraph)):
            self.flush_paragraph()
        self.paragraph.append(line)

    def starts_list_item(self, line: Line) -> bool:
        if LIST_RE.match(line.text):
            return True
        if line.x0 < self.margin + 12.0:
            return False
        if self.list_open and self.list_indent is not None:
            if line.x0 > self.list_indent + 5.0:
                return False  # ligne de continuation d'une puce
            return not self.list_items or ends_sentence(self.list_items[-1])
        return not self.paragraph or self.paragraph[-1].ends_sentence


def header_key(row: list[str]) -> tuple[str, ...]:
    return tuple(cell.lower() for cell in row)


def ends_sentence(text: str) -> bool:
    return bool(SENTENCE_END.search(text.strip().rstrip("`*")))


def finalize(text: str) -> str:
    """Recolle les marques Markdown coupées par un retour à la ligne du PDF."""
    text = re.sub(r"\*\*\s+\*\*", " ", text)
    return re.sub(r"\s{2,}", " ", text)


def to_list_item(text: str) -> str:
    if LIST_RE.match(text):
        return re.sub(r"^[-–—•]\s+", "- ", text)
    return "- " + text


def continues_paragraph(previous: Line, line: Line, base: float) -> bool:
    if previous.page != line.page:
        return not previous.ends_sentence
    if line.y0 - previous.y1 > 8.0:
        return False
    if line.x0 < base - 4.0:
        return False
    return not previous.ends_sentence or previous.x1 > line.x0 + 40


def join_lines(texts: list[str]) -> str:
    result = ""
    for text in texts:
        if not result:
            result = text
        elif result.endswith("-`") and text.startswith("`"):
            result = result[:-1] + text[1:]  # mot coupé entre deux marques de code
        elif result.endswith("-") and text[:1].islower():
            result += text
        elif result.endswith(("«", "(", "/", "’", "'")):
            result += text
        else:
            result += " " + text
    return result


def render(block: Block) -> str:
    if block.kind == "h1":
        return f"# {block.text}"
    if block.kind == "h2":
        return f"## {block.text}"
    if block.kind == "quote":
        return f"> {block.text}"
    if block.kind == "code":
        return "```text\n" + block.text + "\n```"
    if block.kind == "table":
        return render_table(block.rows)
    return finalize(block.text)


def render_table(rows: list[list[str]]) -> str:
    if not rows:
        return ""
    width = max(len(row) for row in rows)
    rows = [row + [""] * (width - len(row)) for row in rows]
    header, *body = rows
    out = ["| " + " | ".join(escape_cell(cell) for cell in header) + " |"]
    out.append("|" + "|".join(" --- " for _ in header) + "|")
    for row in body:
        out.append("| " + " | ".join(escape_cell(cell) for cell in row) + " |")
    return "\n".join(out)


def escape_cell(text: str) -> str:
    return text.replace("|", "\\|") or " "


def split_chapters(blocks: list[Block]) -> list[tuple[str, list[Block]]]:
    chapters: list[tuple[str, list[Block]]] = []
    current: list[Block] | None = None
    part = ""
    for block in blocks:
        if block.kind == "h1" and PART_RE.match(block.text):
            part = block.text
            continue
        if block.kind == "h1" and CHAPTER_RE.match(block.text):
            current = []
            chapters.append((block.text, current))
            if part:
                current.append(Block("quote", text=part))
                part = ""
            continue
        if block.kind == "h1":
            continue  # titre du document
        if current is not None:
            current.append(block)
    return chapters


def chapter_markdown(title: str, blocks: list[Block], pdf_name: str, collection: str) -> str:
    parts = [f"# {title}", "", f"*Extrait de « {collection} » : `{pdf_name}` (PDF non versionné).*", ""]
    for block in blocks:
        rendered = render(block)
        if rendered:
            parts.extend([rendered, ""])
    return re.sub(r"\n{3,}", "\n\n", "\n".join(parts)).strip() + "\n"


def convert(pdf: Path, out_dir: Path, collection: str | None) -> list[Path]:
    doc = pymupdf.open(pdf)
    collection = collection or (doc.metadata.get("title") or pdf.stem).replace("\ufffd", "—")
    pages = read_lines(doc)

    margins = Counter(
        round(line.x0) for page in pages for line in page if BODY_MIN <= line.size <= BODY_MAX and line.mono < 0.5 and line.x0 < 120
    )
    margin = float(min(margins, default=46))

    assembler = Assembler(margin)
    for page in doc:
        assembler.add_page(page_items(page, pages[page.number]))
    assembler.flush_all()

    out_dir.mkdir(parents=True, exist_ok=True)
    written: list[Path] = []
    index = [f"# {collection}", "", f"Source : `{pdf.name}` (PDF non versionné).", "", "## Chapitres", ""]
    for title, blocks in split_chapters(assembler.blocks):
        name = chapter_filename(title)
        (out_dir / name).write_text(chapter_markdown(title, blocks, pdf.name, collection), encoding="utf-8")
        written.append(out_dir / name)
        index.append(f"- [{title}]({name})")
    (out_dir / "README.md").write_text("\n".join(index).strip() + "\n", encoding="utf-8")
    return written


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--pdf", required=True, type=Path)
    parser.add_argument("--out", required=True, type=Path)
    parser.add_argument("--collection", default=None, help="titre de la collection (par défaut : métadonnées du PDF)")
    args = parser.parse_args()
    written = convert(args.pdf, args.out, args.collection)
    print(f"{len(written)} chapitre(s) écrit(s) dans {args.out}")


if __name__ == "__main__":
    main()
