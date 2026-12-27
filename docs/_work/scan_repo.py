from pathlib import Path
import re, json

root = Path(__file__).resolve().parents[2]
out = []
def read(p):
    try: return p.read_text(encoding="utf-8-sig")
    except Exception: return ""

out.append("# Controller endpoints")
for p in sorted((root / "Controllers").glob("*.cs")):
    s = read(p)
    if not s: continue
    lines = s.splitlines()
    cls = re.search(r"class\s+(\w+)", s)
    class_name = cls.group(1) if cls else p.stem
    route = None
    auth = []
    for i,line in enumerate(lines):
        t = line.strip()
        if re.match(r"\[Route\(", t): route = t
        if re.match(r"\[(?:Authorize|AllowAnonymous|EnableRateLimiting|ValidateAntiForgeryToken|IgnoreAntiforgeryToken)", t): auth.append(t)
        m = re.match(r"\[Http(Get|Post|Put|Delete|Patch)?(?:\(\s*(?:\"([^\"]*)\")?)?", t)
        if m:
            verb = (m.group(1) or "ANY").upper()
            sub = m.group(2) or ""
            method = ""
            for look in lines[i+1:i+5]:
                mm = re.search(r"(?:public|private|protected)\s+(?:async\s+)?[\w<>?,.\[\] ]+\s+(\w+)\s*\(", look)
                if mm: method=mm.group(1); break
            out.append(f"{p.name}:{i+1} | {class_name}.{method} | {verb} {route or ''} {sub} | {'; '.join(auth[-3:])}")

out.append("\n# Database DbSets")
context = read(root / "Data" / "StockMindDb.cs") + "\n" + read(root / "Data" / "StockMindDb.Registration.cs")
for m in re.finditer(r"(?:virtual\s+)?DbSet<([^>]+)>\s+(\w+)", context): out.append(f"{m.group(2)}: {m.group(1)}")

out.append("\n# Entity classes and properties")
files = list((root / "Models" / "Database").rglob("*.cs")) + list((root / "Models").glob("*.cs"))
seen=set()
for p in sorted(files):
    s=read(p)
    for cm in re.finditer(r"\bclass\s+(\w+)(?:\s*<[^>]+>)?[^\{]*\{", s):
        name=cm.group(1)
        start=cm.end(); depth=1; j=start
        while j < len(s) and depth:
            if s[j]=='{': depth+=1
            elif s[j]=='}': depth-=1
            j+=1
        block=s[start:j-1]
        props=[]
        for pm in re.finditer(r"public\s+(?:(?:virtual|override|new|static|sealed|partial)\s+)*([\w?.<>\[\], ]+)\s+(\w+)\s*\{\s*get;",block):
            typ=' '.join(pm.group(1).split()); prop=pm.group(2)
            if prop not in {"Equals", "GetHashCode"}: props.append(f"{prop}:{typ}")
        # Include only likely entities / mapped types: database folder or custom types in context.
        if p.parent.name == "Database" or name in context:
            key = (name, p.name)
            if key in seen: continue
            seen.add(key)
            out.append(f"{p.relative_to(root)} | {name} | " + ", ".join(props))

out.append("\n# Tests")
for p in sorted((root / "Tests").rglob("*.cs")):
    if any(x in p.parts for x in ("bin", "obj")): continue
    s=read(p)
    for m in re.finditer(r"\[(Fact|Theory)\][\s\r\n]*(?:\[[^\]]+\][\s\r\n]*)*(?:public|private|protected)\s+(?:async\s+)?[\w<>?\[\], ]+\s+(\w+)\s*\(",s):
        out.append(f"{p.relative_to(root)} | {m.group(1)} | {m.group(2)}")

out.append("\n# View files")
for p in sorted((root / "Views").rglob("*.cshtml")):
    if "Preview" not in p.parts and p.name not in {"_ViewStart.cshtml", "_ViewImports.cshtml"}: out.append(str(p.relative_to(root)))

(root / "docs" / "_work" / "repo_scan.txt").write_text("\n".join(out), encoding="utf-8")
print("Wrote docs/_work/repo_scan.txt")
