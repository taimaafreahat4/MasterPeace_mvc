from pathlib import Path
from docx import Document

source = Path(r"C:\Users\user\Downloads\Project_Documentation_Template (1).docx")
doc = Document(source)
out = []
out.append(f"sections={len(doc.sections)} paragraphs={len(doc.paragraphs)} tables={len(doc.tables)}")
for i, section in enumerate(doc.sections):
    out.append(f"SECTION {i}: page={section.page_width.inches:.2f}x{section.page_height.inches:.2f}in orient={section.orientation} margins={section.top_margin.inches:.2f},{section.right_margin.inches:.2f},{section.bottom_margin.inches:.2f},{section.left_margin.inches:.2f} header={section.header_distance.inches:.2f} footer={section.footer_distance.inches:.2f}")
    out.append(" header: " + " | ".join(p.text for p in section.header.paragraphs))
    out.append(" footer: " + " | ".join(p.text for p in section.footer.paragraphs))
out.append("STYLES")
for style in doc.styles:
    if style.type == 1 and style.name in {"Normal", "Title", "Subtitle", "Heading 1", "Heading 2", "Heading 3", "Caption"}:
        font = style.font
        out.append(f"{style.name}: font={font.name} size={font.size.pt if font.size else None} bold={font.bold} color={font.color.rgb if font.color and font.color.rgb else None}; before={style.paragraph_format.space_before.pt if style.paragraph_format.space_before else None},after={style.paragraph_format.space_after.pt if style.paragraph_format.space_after else None}")
out.append("BODY ORDER")
body = doc.element.body
for child in body.iterchildren():
    tag = child.tag.rsplit("}", 1)[-1]
    if tag == "p":
        from docx.text.paragraph import Paragraph
        p = Paragraph(child, doc)
        text = p.text.replace("\n", " / ")
        if text.strip():
            out.append(f"P [{p.style.name}] {text}")
    elif tag == "tbl":
        from docx.table import Table
        t = Table(child, doc)
        out.append(f"TABLE {len(t.rows)}x{len(t.columns)} style={t.style.name if t.style else None}")
        for ri, row in enumerate(t.rows):
            out.append(f" R{ri}: " + " || ".join(cell.text.replace("\n", " / ") for cell in row.cells))
Path("docs/_work/template_structure.txt").write_text("\n".join(out), encoding="utf-8")
print("Wrote docs/_work/template_structure.txt")
