# Template artifact contract

## Reference

- Retained reference: `C:\Users\user\Downloads\Project_Documentation_Template (1).docx`
- SHA-256: `eaec251fd4e88f5653b6a073bd484df36cf92edba013f6e8d2ed76e295e9d39c`
- Size: 61,209 bytes
- Reference render: `docs/_work/template-render/template.pdf`, 13 pages; page renders are under `docs/_work/template-render/`.
- The reference is left unchanged. Editing occurs on a copy under `docs/final/`.

## Page and type system

- One section, US Letter portrait, 8.50 × 11.00 inches.
- Margins: top/bottom 0.68 inches; left/right 0.78 inches.
- Header/footer distance: 0.50 inches; both are empty in the source.
- Normal: Aptos 10 pt, dark blue-grey `#263445`, 5 pt after.
- Heading 1: 21 pt bold, `#142B4A`, 11 pt before.
- Heading 2: 14 pt bold, teal `#13A6A0`, 11 pt before.
- Heading 3: 11 pt bold, orange `#F58220`, 11 pt before.
- Title: 34 pt bold, `#142B4A`, 11 pt before. Subtitle: 12 pt, `#4F81BD`.
- Caption: 9 pt bold, `#4F81BD`.
- The document uses a white background, compact paragraphs, dark navy table headings, thin grid borders, and native numbered section headings.

## Content flow and editing slots

1. Cover title and Project Information table. Preserve cover layout; fill confirmed product data and retain explicitly marked human-input placeholders.
2. Remove the “Before You Start” section, its guidelines, and its suggested-structure table.
3. Keep Document Control; replace sample rows with the actual documentation record and unresolved owner fields.
4. Keep Sections 1–9 and their order. Replace all instructional paragraphs with evidence-based content. Expand the existing role, story, requirement, use-case, entity, integration, feature, test, objective, issue, team, milestone, guide, enhancement, and glossary tables with native rows using their original table styling.
5. Add a linked contents page, list of figures, and list of tables after Document Control.
6. Add numbered diagrams/screenshots, captions, and short explanations within Sections 3 and 4. Keep source diagrams in `docs/diagrams/src/` and rendered images in `docs/diagrams/png/`.
7. Keep the Final Submission Checklist and Supervisor / Evaluation Sign-off table. Tick only verifiable items; leave sign-off cells blank.

## Package preservation and fidelity gates

- Source package: one portrait section, no header/footer content, 24 tables and 199 body paragraphs.
- Preserve source theme, styles, numbering definitions, table look, page size, and margins.
- Retain the source template byte-for-byte. Validate the copy in Microsoft Word PDF export, then inspect every rendered page for wrapping, clipping, page-number behavior, table breaks, and missing figures.
