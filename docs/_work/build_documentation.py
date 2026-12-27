from __future__ import annotations

import re
import shutil
from pathlib import Path
from collections import defaultdict

from docx import Document
from docx.enum.text import WD_ALIGN_PARAGRAPH, WD_BREAK
from docx.enum.style import WD_STYLE_TYPE
from docx.enum.table import WD_CELL_VERTICAL_ALIGNMENT
from docx.shared import Inches, Pt, RGBColor
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.text.paragraph import Paragraph
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
DOC = None
TEMPLATE = Path(r"C:\Users\user\Downloads\Project_Documentation_Template (1).docx")
FINAL = ROOT / "docs" / "final"
DIAGRAM_SRC = ROOT / "docs" / "diagrams" / "src"
DIAGRAM_PNG = ROOT / "docs" / "diagrams" / "png"
SCREENSHOTS = ROOT / "docs" / "screenshots"
WORK = ROOT / "docs" / "_work"
for directory in (FINAL, DIAGRAM_SRC, DIAGRAM_PNG, SCREENSHOTS, WORK):
    directory.mkdir(parents=True, exist_ok=True)

NAVY = "10264A"
NAVY2 = "07162E"
PURPLE = "7138E8"
LAVENDER = "EEE7FF"
TEAL = "13A6A0"
INK = "263445"
MUTED = "536A87"
ORANGE = "F58220"
YELLOW = "FFF2A8"


def add_field(paragraph, instruction: str):
    begin = OxmlElement("w:fldChar")
    begin.set(qn("w:fldCharType"), "begin")
    text = OxmlElement("w:instrText")
    text.set(qn("xml:space"), "preserve")
    text.text = instruction
    separate = OxmlElement("w:fldChar")
    separate.set(qn("w:fldCharType"), "separate")
    result = OxmlElement("w:t")
    result.text = "Update field in Word"
    end = OxmlElement("w:fldChar")
    end.set(qn("w:fldCharType"), "end")
    r = OxmlElement("w:r")
    r.append(begin)
    paragraph._p.append(r)
    r2 = OxmlElement("w:r")
    r2.append(text)
    paragraph._p.append(r2)
    r3 = OxmlElement("w:r")
    r3.append(separate)
    r3.append(result)
    paragraph._p.append(r3)
    r4 = OxmlElement("w:r")
    r4.append(end)
    paragraph._p.append(r4)


def insert_paragraph_after(element, text="", style="Normal"):
    p = OxmlElement("w:p")
    element.addnext(p)
    paragraph = Paragraph(p, DOC)
    paragraph.style = style
    if text:
        run = paragraph.add_run(text)
        apply_run(run)
    return paragraph


def insert_paragraph_before_table(table, text, style="TableCaption"):
    p = OxmlElement("w:p")
    table._tbl.addprevious(p)
    paragraph = Paragraph(p, table._parent)
    paragraph.style = style
    run = paragraph.add_run(text)
    apply_run(run)
    paragraph.paragraph_format.keep_with_next = True
    return paragraph


def apply_run(run, size=None, bold=None, color=INK, highlight=False):
    run.font.name = "Aptos"
    run._element.rPr.rFonts.set(qn("w:eastAsia"), "Aptos")
    if size:
        run.font.size = Pt(size)
    if bold is not None:
        run.bold = bold
    run.font.color.rgb = RGBColor.from_string(color)
    if highlight:
        run.font.highlight_color = 7  # yellow


def set_paragraph(paragraph, text, bold_prefix=None):
    paragraph.clear()
    if bold_prefix and text.startswith(bold_prefix):
        a = paragraph.add_run(bold_prefix)
        apply_run(a, bold=True, color=NAVY)
        b = paragraph.add_run(text[len(bold_prefix):])
        apply_run(b)
    else:
        run = paragraph.add_run(text)
        apply_run(run, highlight=text.startswith("[TO BE CONFIRMED BY TEAM:"))
    paragraph.paragraph_format.space_after = Pt(5)
    return paragraph


def set_cell(cell, text, header=False):
    cell.text = ""
    cell.vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER
    p = cell.paragraphs[0]
    p.paragraph_format.space_before = Pt(1)
    p.paragraph_format.space_after = Pt(2)
    p.paragraph_format.line_spacing = 1.0
    r = p.add_run(str(text))
    apply_run(r, size=8 if not header else 8.3, bold=header or None,
              color="FFFFFF" if header else INK,
              highlight=str(text).startswith("[TO BE CONFIRMED BY TEAM:"))
    if header:
        tcPr = cell._tc.get_or_add_tcPr()
        shd = tcPr.find(qn("w:shd"))
        if shd is None:
            shd = OxmlElement("w:shd")
            tcPr.append(shd)
        shd.set(qn("w:fill"), NAVY)


def set_table(table, rows, widths=None):
    if not rows:
        return
    cols = len(rows[0])
    while len(table.columns) < cols:
        table.add_column(Inches(1.0))
    while len(table.columns) > cols:
        last = table.columns[-1]._gridCol
        last.getparent().remove(last)
    while len(table.rows) > 1:
        table._tbl.remove(table.rows[-1]._tr)
    if len(table.rows[0].cells) != cols:
        # Template tables are rectangular; rebuild the first row when changing column count.
        table._tbl.remove(table.rows[0]._tr)
        table.add_row()
    for i, row_data in enumerate(rows):
        row = table.rows[0] if i == 0 else table.add_row()
        for j, value in enumerate(row_data):
            set_cell(row.cells[j], value, header=i == 0)
        trPr = row._tr.get_or_add_trPr()
        cant = OxmlElement("w:cantSplit")
        trPr.append(cant)
        if i == 0:
            repeat = OxmlElement("w:tblHeader")
            repeat.set(qn("w:val"), "true")
            trPr.append(repeat)
    table.style = "Table Grid"
    table.autofit = True
    if widths:
        for row in table.rows:
            for idx, width in enumerate(widths):
                if idx < len(row.cells):
                    row.cells[idx].width = Inches(width)


def find_paragraph(doc, starts):
    for p in doc.paragraphs:
        if p.text.strip().startswith(starts):
            return p
    raise RuntimeError(f"paragraph not found: {starts}")


def find_table_by_header(doc, first_cell):
    for table in doc.tables:
        if table.rows and table.cell(0, 0).text.strip() == first_cell:
            return table
    raise RuntimeError(f"table not found: {first_cell}")


def remove_paragraph(paragraph):
    paragraph._p.getparent().remove(paragraph._p)


def add_picture_after(paragraph, image_path, width=6.65):
    p = OxmlElement("w:p")
    paragraph._p.addnext(p)
    inserted = Paragraph(p, paragraph._parent)
    inserted.alignment = WD_ALIGN_PARAGRAPH.CENTER
    inserted.paragraph_format.space_before = Pt(2)
    inserted.paragraph_format.space_after = Pt(4)
    inserted.add_run().add_picture(str(image_path), width=Inches(width))
    return inserted


def add_caption_after(paragraph, text):
    return insert_paragraph_after(paragraph._p, text, "FigureCaption")


def wrap_text(draw, text, font, max_width):
    words = text.split()
    lines, current = [], ""
    for word in words:
        trial = word if not current else current + " " + word
        if draw.textbbox((0, 0), trial, font=font)[2] <= max_width:
            current = trial
        else:
            if current:
                lines.append(current)
            current = word
    if current:
        lines.append(current)
    return lines


def draw_flow(path, title, nodes, edges, width=1800, height=950, vertical=False):
    image = Image.new("RGB", (width, height), "#F7F4FF")
    d = ImageDraw.Draw(image)
    font = ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf", 29)
    small = ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf", 21)
    bold = ImageFont.truetype(r"C:\Windows\Fonts\arialbd.ttf", 37)
    d.rounded_rectangle((22, 22, width-22, height-22), radius=30, fill="#FFFFFF", outline="#DAD2F4", width=3)
    d.text((70, 52), title, fill="#10264A", font=bold)
    if vertical:
        cols = min(3, len(nodes))
        rows = (len(nodes) + cols - 1) // cols
        cellw = (width-150)//cols
        cellh = (height-210)//rows
        positions = []
        for i in range(len(nodes)):
            col, row = i % cols, i // cols
            x = 75 + col*cellw + 25
            y = 155 + row*cellh + 20
            positions.append((x, y, x+cellw-55, y+cellh-50))
    else:
        cols = len(nodes)
        cellw = (width-150)//cols
        positions = [(75+i*cellw+20, 335, 75+(i+1)*cellw-25, 585) for i in range(cols)]
    for a, b, label in edges:
        x1, y1, x2, y2 = positions[a]
        tx1, ty1, tx2, ty2 = positions[b]
        start=(x2+6,y1+(y2-y1)//2) if (b>a and not vertical) else ((x1+(x2-x1)//2, y2+5))
        end=(tx1-10,ty1+(ty2-ty1)//2) if (b>a and not vertical) else ((tx1+(tx2-tx1)//2, ty1-10))
        d.line((start,end), fill="#8B5CF6", width=6)
        if not vertical or b>a:
            ex,ey=end
            if b>a:
                d.polygon([(ex,ey),(ex-20,ey-12),(ex-20,ey+12)], fill="#8B5CF6")
            else:
                d.polygon([(ex,ey),(ex-12,ey+20),(ex+12,ey+20)], fill="#8B5CF6")
        if label:
            mx, my=(start[0]+end[0])//2,(start[1]+end[1])//2-36
            box=d.textbbox((0,0),label,font=small)
            d.rounded_rectangle((mx-5,my-3,mx+box[2]+9,my+box[3]+4),radius=8,fill="#FFFFFF")
            d.text((mx,my),label,fill="#536A87",font=small)
    for i,node in enumerate(nodes):
        x1,y1,x2,y2=positions[i]
        fill = "#10264A" if i in (0,len(nodes)-1) else ("#7138E8" if i%2 else "#13A6A0")
        d.rounded_rectangle((x1,y1,x2,y2),radius=26,fill=fill)
        lines=[]
        for part in node.split("\n"):
            lines += wrap_text(d,part,font,(x2-x1)-44)
        heights=[d.textbbox((0,0),s,font=font)[3] for s in lines]
        yy=y1+((y2-y1)-sum(heights)-14*(len(lines)-1))//2
        for line,h in zip(lines,heights):
            box=d.textbbox((0,0),line,font=font)
            d.text((x1+(x2-x1-box[2])//2,yy),line,fill="#FFFFFF",font=font)
            yy+=h+14
    image.save(path, dpi=(220,220))


def draw_sequence(path, title, participants, events):
    width,height=1800,1150
    image=Image.new("RGB",(width,height),"#F7F4FF")
    d=ImageDraw.Draw(image)
    f=ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf",23)
    fb=ImageFont.truetype(r"C:\Windows\Fonts\arialbd.ttf",35)
    d.rounded_rectangle((22,22,width-22,height-22),radius=28,fill="#FFFFFF",outline="#DAD2F4",width=3)
    d.text((60,55),title,font=fb,fill="#10264A")
    n=len(participants); colw=(width-130)//n; xs=[80+i*colw+colw//2 for i in range(n)]
    top=160; bottom=height-85
    for x,name in zip(xs,participants):
        d.rounded_rectangle((x-colw//2+15,top,x+colw//2-15,top+75),radius=18,fill="#10264A")
        bb=d.textbbox((0,0),name,font=f)
        d.text((x-bb[2]//2,top+23),name,font=f,fill="#FFFFFF")
        for yy in range(top+80,bottom,24): d.line((x,yy,x,yy+11),fill="#9BA9BC",width=3)
    step=(bottom-top-135)//len(events)
    for i,(a,b,label) in enumerate(events):
        y=top+115+i*step
        x1,x2=xs[a],xs[b]
        d.line((x1,y,x2,y),fill="#7138E8" if a<b else "#13A6A0",width=4)
        if a<b: d.polygon([(x2,y),(x2-15,y-9),(x2-15,y+9)],fill="#7138E8")
        else: d.polygon([(x2,y),(x2+15,y-9),(x2+15,y+9)],fill="#13A6A0")
        box=d.textbbox((0,0),label,font=f)
        mid=(x1+x2)//2
        d.rounded_rectangle((mid-box[2]//2-8,y-35,mid+box[2]//2+8,y-8),radius=5,fill="#FFFFFF")
        d.text((mid-box[2]//2,y-33),label,font=f,fill="#263445")
    image.save(path,dpi=(220,220))


def make_diagrams():
    diagrams = {
        "architecture": ("Stock Mind component architecture", ["Buyer / Seller / Admin\nWeb browser" ,"ASP.NET Core MVC\nRazor + JSON APIs", "Application services\nworkflow + validation", "EF Core 10\nSQL Server"], [(0,1,"HTTPS / forms"),(1,2,"calls"),(2,3,"queries + transactions")]),
        "purchase_flow": ("Order and payment workflow", ["Browse listing\nunit or whole lot", "Cart + checkout\nvalidate stock / address", "Payment choice\nCOD or PayPal", "Order + payment\nrecorded in SQL", "Shipment + delivery\ntrack and confirm"], [(0,1,"add / set"),(1,2,"submit"),(2,3,"verified outcome"),(3,4,"fulfillment")]),
        "use_cases": ("Role-oriented use cases", ["Visitor\nBrowse / register", "Buyer\nCart / pay / track", "Seller\nList / analyze / sell", "Admin\nModerate / report"], [(0,1,"sign in"),(1,2,"may also sell"),(2,3,"approval / support")]),
        "data_model": ("Core relational model", ["User + Role\nBuyer / Seller / Admin", "SellerProfile\nstore + locations", "Product + Inventory\nmoderation + stock", "Listing\nunit / whole lot", "Order + OrderItem\nshipment + payment", "CommissionEntry\nmonthly statement"], [(0,1,"1:0..1"),(1,2,"1:many"),(2,3,"1:many"),(3,4,"1:many"),(4,5,"paid eligible sales")]),
        "ai_flow": ("Customer AI and product-draft flow", ["Chat request\ntext / image / voice", "CustomerAI API\nvalidate + scope", "Catalog + role context\nsearch existing data", "Configured model\nGemini / Nemotron / Flux", "Answer / draft\nreview before publish"], [(0,1,"request"),(1,2,"context"),(2,3,"grounded prompt"),(3,4,"response + links")]),
    }
    mermaids = {
        "architecture": "flowchart LR\n  C[Buyer, Seller, Admin browser] -->|HTTPS forms and requests| MVC[ASP.NET Core MVC, Razor, JSON APIs]\n  MVC --> S[Application services and validation]\n  S --> EF[Entity Framework Core 10]\n  EF --> DB[(SQL Server)]\n  S --> AI[Configured AI providers: Gemini, NVIDIA, local Ollama, Flux]\n  S --> PAY[PayPal and JoPACC adapters]\n  S --> MAIL[SMTP email via MailKit]\n  S --> PDF[QuestPDF reports]\n  S --> ML[ONNX photo model]",
        "purchase_flow": "flowchart LR\n  A[Browse an approved listing] --> B[Add unit quantity or one whole lot]\n  B --> C[Checkout validates price and stock]\n  C --> D{Payment method}\n  D -->|Cash on delivery| E[Create order and pending payment]\n  D -->|PayPal| F[Create and capture PayPal order]\n  F --> G[Verify status, amount, currency and reference]\n  E --> H[Persist order, items, inventory movement]\n  G --> H\n  H --> I[Seller fulfils; shipment is tracked]\n  I --> J[Delivery evidence and buyer feedback]",
        "use_cases": "flowchart LR\n  V[Visitor] --> V1[Browse marketplace]\n  V --> V2[Register or sign in]\n  B[Buyer] --> B1[Cart and checkout]\n  B --> B2[Track order and invoice]\n  S[Seller] --> S1[Manage store, stock and listings]\n  S --> S2[Analyze purchase or surplus]\n  S --> S3[Review statements and pay commission]\n  A[Administrator] --> A1[Moderate products and sellers]\n  A --> A2[Manage orders and delivery]\n  A --> A3[Review reports and settlements]",
        "data_model": "erDiagram\n  ROLE ||--o{ USER : grants\n  USER ||--o| SELLER_PROFILE : may_have\n  SELLER_PROFILE ||--o{ PRODUCT : owns\n  PRODUCT ||--o| INVENTORY : tracks\n  PRODUCT ||--o{ LISTING : publishes\n  USER ||--o| CART : owns\n  CART ||--o{ CART_ITEM : contains\n  LISTING ||--o{ CART_ITEM : selected\n  USER ||--o{ ORDER : places\n  ORDER ||--|{ ORDER_ITEM : contains\n  LISTING ||--o{ ORDER_ITEM : snapshots\n  ORDER ||--o{ PAYMENT : paid_by\n  ORDER ||--o{ SHIPMENT : fulfilled_by\n  SELLER_PROFILE ||--o{ COMMISSION_ENTRY : accrues\n  SELLER_PROFILE ||--o{ MONTHLY_STATEMENT : summarized_in",
        "ai_flow": "sequenceDiagram\n  actor User\n  participant API as CustomerAIController\n  participant Svc as CustomerAIService\n  participant Catalog as Product search + SQL data\n  participant Model as Gemini / Nemotron / Flux\n  User->>API: chat text or attach image\n  API->>Svc: validate request and conversation ownership\n  Svc->>Catalog: resolve products and permitted role context\n  Catalog-->>Svc: current listing facts and links\n  Svc->>Model: grounded prompt / image task\n  Model-->>Svc: text or generated image result\n  Svc-->>API: response, products, actions, status\n  API-->>User: show answer or seller listing draft\n  Note over User,API: Draft data is presented for human review before publish",
        "navigation": "flowchart TD\n  HOME[Home / About / Help] --> MARKET[Marketplace and product details]\n  MARKET --> BUYER[Buyer workspace: cart, orders, invoice]\n  MARKET --> SELLER[Seller workspace: store, listing, inventory]\n  SELLER --> AI[Forecast, purchase analysis, surplus]\n  SELLER --> FIN[Statements and commission payment]\n  ADMIN[Admin console] --> MOD[Users, seller and product approvals]\n  ADMIN --> DELIVERY[Orders, delivery and support]\n  ADMIN --> REPORT[Store reports and statements]",
        "auth_sequence": "sequenceDiagram\n  actor User\n  participant Account as AccountController\n  participant DB as SQL Server\n  participant SMTP as SMTP sender\n  User->>Account: login or request password reset\n  Account->>DB: verify account / create hashed reset token\n  DB-->>Account: role + account state / token metadata\n  Account-->>User: role cookie / generic reset notice\n  Account->>SMTP: send reset link when account exists\n  User->>Account: submit reset token + new password\n  Account->>DB: verify expiry/use state; hash password; consume token\n  DB-->>User: one-time success or safe failure",
    }
    for name, source in mermaids.items():
        (DIAGRAM_SRC / f"{name}.mmd").write_text(source + "\n", encoding="utf-8")
    draw_flow(DIAGRAM_PNG/"architecture.png", *diagrams["architecture"])
    draw_flow(DIAGRAM_PNG/"purchase-flow.png", *diagrams["purchase_flow"])
    draw_flow(DIAGRAM_PNG/"use-cases.png", *diagrams["use_cases"])
    draw_flow(DIAGRAM_PNG/"data-model.png", *diagrams["data_model"])
    draw_sequence(DIAGRAM_PNG/"ai-flow.png", "Customer AI request and response",
        ["User", "Customer AI API", "AI service", "Catalog / SQL", "Configured model"],
        [(0,1,"text / image"),(1,2,"validate + scope"),(2,3,"retrieve current facts"),(3,2,"products + context"),(2,4,"grounded request"),(4,2,"response / draft"),(2,1,"status + links"),(1,0,"render result")])
    draw_sequence(DIAGRAM_PNG/"auth-sequence.png", "Authentication and password recovery sequence",
        ["User", "AccountController", "SQL Server", "SMTP sender"],
        [(0,1,"login / forgot password"),(1,2,"verify / create token"),(2,1,"role or token state"),(1,0,"cookie / generic notice"),(1,3,"send reset link"),(0,1,"submit token + password"),(1,2,"expire-check, hash, consume"),(2,0,"one-time result")])
    draw_flow(DIAGRAM_PNG/"navigation.png", "Stock Mind navigation and workspace groups",
        ["Public pages\nHome / Marketplace", "Buyer workspace\nCart / Orders / Invoice", "Seller workspace\nListings / Inventory", "Seller analysis\nForecast / Surplus", "Admin console\nReview / Reports"],
        [(0,1,"purchase"),(0,2,"seller role"),(2,3,"analyze"),(2,4,"admin is separate")])
    # A sequence-specific rendering keeps the call order readable at document size.
    draw_sequence(DIAGRAM_PNG/"purchase-sequence.png", "PayPal checkout sequence (COD uses the alternate branch)",
        ["Buyer", "Cart / Orders", "PayPal service", "SQL Server"],
        [(0,1,"submit checkout"),(1,2,"create order"),(2,3,"persist pending payment"),(0,2,"approve payment"),(2,1,"capture result"),(1,3,"verify and save"),(3,1,"confirmed order")])


US = [
 ("US-01","As a visitor, I want to browse active marketplace listings, so I can discover available products.","High","Open marketplace and product details; approved active listings show seller, offer, price, and availability."),
 ("US-02","As a visitor, I want to create or access an account, so I can use buyer or seller workflows.","High","Register or sign in with the selected role; invalid credentials and role mismatch are rejected."),
 ("US-03","As an account holder, I want to recover a forgotten password, so I can regain access safely.","High","A valid, single-use, time-limited token changes the password; unknown email receives the same generic notice."),
 ("US-04","As a buyer, I want to search, filter, and compare listings, so I can find a suitable offer.","High","Search and category/filter controls return matching active listings and details."),
 ("US-05","As a buyer, I want to manage cart quantities including whole lots, so I can order the intended number of units.","High","Cart line and totals use unit/lot rules and server-side availability validation."),
 ("US-06","As a buyer, I want to check out with supported payment methods, so I can place an order.","High","Checkout validates delivery data, records an order, and captures PayPal only after amount/currency verification; COD remains available."),
 ("US-07","As a buyer, I want to view invoices and track an order, so I can follow fulfillment and report an issue.","High","Owned order details show status, shipment progress and invoice; feedback is available after delivery."),
 ("US-08","As a seller, I want to manage my profile and store locations, so buyers can identify the business and fulfillment point.","High","Seller can save profile/location details; routes are seller-authorized."),
 ("US-09","As a seller, I want to draft and submit products with photos, so an administrator can review them before publication.","High","Submitted product has moderation state; public listing requires approval; photo checks reject unsupported/unsafe input."),
 ("US-10","As a seller, I want to publish unit or whole-lot offers, so I can sell the quantity on my terms.","High","Listing snapshots offer type, price and lot units; whole-lot totals are multiplied once in cart/order."),
 ("US-11","As a seller, I want to see orders, sales, inventory and monthly statements, so I can manage operations and earnings.","High","Seller sees owned records and sales/commission breakdown; statement balances come from ledger entries."),
 ("US-12","As a seller, I want to pay outstanding platform commission using one PayPal checkout, so I can settle the amount due.","High","Payable JOD is converted using configured rate, captured amount/currency is verified, and settlement is allocated idempotently."),
 ("US-13","As a seller, I want to review subscription plans and payment status, so I can request or activate seller tools.","Medium","Plan, payment and admin review states are visible; activation follows verified payment/review."),
 ("US-14","As a seller, I want to evaluate a supplier purchase, so I can compare expected demand, costs, timing and profit.","High","Analysis distinguishes unknown evidence from zero, includes known costs and returns, and reports a recommendation with inputs."),
 ("US-15","As a seller, I want to forecast demand against available stock, so I can plan replenishment.","High","Forecast uses delivered sales for selected 7/30/60/90 day period and compares expected units with unreserved stock."),
 ("US-16","As a seller, I want surplus and bundle recommendations, so I can choose whether to discount, bundle or transfer stock.","Medium","Recommendation uses catalog, stock and local rules; seller confirms before a listing/transfer is committed."),
 ("US-17","As a shopper, I want the assistant to answer product, store and outfit questions using marketplace facts, so I can decide what to buy.","Medium","Assistant returns catalog-linked results when available and scopes private order facts to the signed-in owner."),
 ("US-18","As a shopper, I want image/voice assistance and image generation when configured, so I can describe or visualize a product request.","Low","Status reports configuration; uploads are validated; unavailable provider returns a controlled error."),
 ("US-19","As a seller, I want to contact an administrator and track replies, so I can resolve store or payment questions.","Medium","Seller-owned thread messages and state are visible only to seller and authorized admins."),
 ("US-20","As an administrator, I want to review users and seller stores, so I can control marketplace access.","High","Admin can approve/verify, change account state, and view audit-relevant status."),
 ("US-21","As an administrator, I want to moderate products and feedback, so public content is reviewed.","High","Approve/reject actions record reviewer, reason and time; pending product is not public."),
 ("US-22","As an administrator, I want to inspect delivery confirmations, so I can resolve signed or disputed deliveries.","High","OTP evidence is single-use, encrypted/canonicalized, rate-limited and tamper-checked; admin can mediate issues."),
 ("US-23","As an administrator, I want to filter store reports, record refunds, finalize statements and review commission receipts, so I can reconcile platform activity.","High","Ledger-derived totals follow selected filter; refunds/receipts and statement status are auditable."),
 ("US-24","As an administrator, I want to manage settings, support requests and seller messages, so I can operate the platform.","Medium","Admin-only routes update configuration or thread state and show actionable status."),
 ("US-25","As a user, I want notification and language/theme preferences, so I can use the site comfortably.","Medium","English/Arabic direction and light/dark/system theme persist in browser preferences; notification preferences save for signed-in users."),
 ("US-26","As a buyer or seller, I want order feedback and invoice access, so I can retain transaction records.","Medium","Invoice access is restricted to buyer/seller on that order; review moderation controls public display."),
 ("US-27","As an administrator, I want marketplace and subscription summaries, so I can monitor registered stores, active listings, sales and commission.","Medium","Report applies selected period/status and separates product sales, commission, and verified subscription revenue."),
]

FR = [
 ("FR-01","The system shall show public product and store pages using active approved listing data.","US-01"),
 ("FR-02","The system shall register, authenticate, and authorize users by stored role and account state.","US-02"),
 ("FR-03","The system shall issue random hashed password reset tokens with expiry, one-active-token enforcement, and one-time use.","US-03"),
 ("FR-04","The system shall search, filter, sort, and display marketplace listings and details.","US-04"),
 ("FR-05","The system shall maintain cart items and calculate unit and lot totals without double multiplication.","US-05"),
 ("FR-06","The system shall validate checkout, create orders/payments, and verify PayPal capture against expected amount and currency.","US-06"),
 ("FR-07","The system shall expose order details, invoices, shipment status, delivery feedback, and review state to authorized parties.","US-07"),
 ("FR-08","The system shall save seller profiles, branches, and branch inventory under seller ownership.","US-08"),
 ("FR-09","The system shall accept seller product submissions and keep them private until admin approval.","US-09"),
 ("FR-10","The system shall store listing method, quantity, unit price, lot price, and lot units and enforce these at cart/order time.","US-10"),
 ("FR-11","The system shall derive monthly sales, commission, earnings, outstanding balance, statements, and settlements from ledger records.","US-11"),
 ("FR-12","The system shall create a commission payment batch, reuse an in-progress PayPal order safely, verify capture, and allocate settlement.","US-12"),
 ("FR-13","The system shall support plan display, checkout/status history, and the repository's manual/admin review path.","US-13"),
 ("FR-14","The system shall analyze purchase quantity using sales, requests, budget, margin, cost, delivery timing and uncertainty evidence.","US-14"),
 ("FR-15","The system shall forecast demand from delivered units over 7/30/60/90 days and compare with free stock.","US-15"),
 ("FR-16","The system shall provide surplus, complement, bundle and transfer workflows with seller confirmation before commitment.","US-16"),
 ("FR-17","The system shall provide role-scoped, catalog-grounded chat responses and product results with conversation ownership checks.","US-17"),
 ("FR-18","The system shall expose provider status and validate image/voice generation or photo analysis requests before provider calls.","US-18"),
 ("FR-19","The system shall support seller/admin conversation start, reply, polling and status changes with role-based access.","US-19"),
 ("FR-20","The system shall restrict user/store management and verification actions to administrators.","US-20"),
 ("FR-21","The system shall record product/feedback moderation decisions and hide unapproved content from public views.","US-21"),
 ("FR-22","The system shall issue/verify delivery OTP evidence and provide admin review for delivery exceptions.","US-22"),
 ("FR-23","The system shall filter reports, record refunds, finalize monthly statements, and confirm recorded settlement receipts.","US-23"),
 ("FR-24","The system shall protect support, settings and message operations using admin/seller ownership authorization.","US-24"),
 ("FR-25","The system shall persist account notification choices and provide browser-persisted English/Arabic and theme modes.","US-25"),
 ("FR-26","The system shall authorize invoice and feedback operations against order ownership and delivery state.","US-26"),
 ("FR-27","The system shall show period-filtered marketplace metrics and separate eligible subscription revenue from product sales.","US-27"),
]


def main():
    global DOC
    make_diagrams()
    if not TEMPLATE.exists():
        raise FileNotFoundError(TEMPLATE)
    doc = Document(str(TEMPLATE))
    DOC = doc
    for name in ("FigureCaption", "TableCaption"):
        if name not in [s.name for s in doc.styles]:
            style = doc.styles.add_style(name, WD_STYLE_TYPE.PARAGRAPH)
            style.base_style = doc.styles["Caption"]
            style.font.name = "Aptos"
            style.font.size = Pt(9)
            style.font.bold = True
            style.font.color.rgb = RGBColor.from_string("4F81BD")
    # Remove template guidance but keep the source template intact.
    guidance = False
    for p in list(doc.paragraphs):
        text = p.text.strip()
        if text == "Before You Start":
            guidance = True
        if text == "Document Control":
            guidance = False
        if guidance:
            remove_paragraph(p)
    # The original second table is the suggested structure guide.
    doc.tables[1]._element.getparent().remove(doc.tables[1]._element)

    # Cover and controlled document record.
    cover = doc.tables[0]
    set_table(cover, [
        ["PROJECT INFORMATION", "DETAILS"],
        ["Project title", "Stock Mind — Multi-vendor Marketplace and Inventory Intelligence Platform"],
        ["Team name", "[TO BE CONFIRMED BY TEAM: official team name]"],
        ["Team members", "[TO BE CONFIRMED BY TEAM: full names and contribution acknowledgements]"],
        ["Main technical trainer / Supervisor", "[TO BE CONFIRMED BY TEAM: supervisor name]"],
        ["Academy / Location", "[TO BE CONFIRMED BY TEAM: academy and campus/location]"],
        ["Cohort", "[TO BE CONFIRMED BY TEAM: cohort number/name]"],
        ["Submission date", "[TO BE CONFIRMED BY TEAM: official submission date]"],
        ["Project version", "Repository working tree at main / 8eb3288 (18 Dec 2026 commit; current changes also documented)"],
    ])
    set_table(doc.tables[1], [
        ["Version", "Date", "Prepared by", "Change summary"],
        ["1.0", "22 December 2026", "[TO BE CONFIRMED BY TEAM: documentation owner]", "Evidence-based implementation and test review; current working tree."],
    ])

    # Insert a field-based contents, figures and tables page after Document Control.
    anchor = doc.tables[1]._tbl
    page = insert_paragraph_after(anchor, "", "Normal")
    page.add_run().add_break(WD_BREAK.PAGE)
    anchor = page._p
    for title, instruction in [
        ("Contents", 'TOC \\o "1-3" \\h \\z \\u'),
        ("List of Figures", 'TOC \\h \\z \\t "FigureCaption,1"'),
        ("List of Tables", 'TOC \\h \\z \\t "TableCaption,1"'),
    ]:
        h = insert_paragraph_after(anchor, title, "Heading 1")
        anchor = h._p
        p = insert_paragraph_after(anchor, "", "Normal")
        add_field(p, instruction)
        anchor = p._p
    # The first numbered section starts a fresh page without a trailing blank page.
    find_paragraph(doc, "1. Project Overview").paragraph_format.page_break_before = True

    paragraphs = {
        "Project summary:": "Stock Mind is a server-rendered ASP.NET Core MVC marketplace for multiple sellers. Buyers can browse active offers, use a cart, check out, view invoices, and track fulfillment. Sellers manage products, locations, listings, inventory, sales, analysis tools, subscriptions, messages, and monthly financial statements. Administrators review sellers and products, oversee orders and delivery evidence, manage feedback/support, and inspect ledger-based reports.",
        "Problem:": "Small merchants need a shared way to publish available stock, receive marketplace orders, understand stock and demand, and reconcile sales with platform commission. Buyers need clear offer and quantity terms, reliable order status, and transaction records. The repository documents these goals as product workflows; no external study or measured market statistics were found.",
        "Current challenges:": "Without a common workflow, store listings, stock availability, purchase decisions, order fulfillment, product approvals, and monthly commission records can become disconnected. This statement describes the problem the application is designed to address; it is not a measured claim about all merchants.",
        "Solution:": "Stock Mind combines public listings with role-protected buyer, seller, and administrator workspaces. SQL Server stores commerce and accounting records. Server-side authorization and validation govern orders, moderation, inventory, statements, and payment confirmation. Configured AI providers support catalog-grounded assistance and seller analysis, while deterministic application rules remain responsible for commerce decisions.",
        "In scope:": "Implemented in this repository: public marketplace and store pages; registration/login/password recovery; carts and orders; COD and configured PayPal checkout; invoices and order tracking; seller store/listing/inventory workflows; product moderation; demand and purchase analysis; surplus/bundle workflows; customer AI; subscriptions; seller finance and commission PayPal settlement; admin delivery, reporting, refunds, messaging, support, and settings; static interface preview.",
        "Out of scope:": "A production host and live URL are not identified. No production service-level objective, real customer feedback, validated recommendation accuracy benchmark, CI/CD deployment evidence, or evaluator demo credentials are present. Static PreviewAssets behavior is local browser storage and is not the persistent MVC system. Provider features requiring keys/models may be unavailable until configured.",
        "Expected value:": "The implemented workflows put product publishing, buyer orders, inventory, delivery, and financial records in a shared application. Forecast and purchase-analysis screens expose their evidence and uncertainty instead of claiming guaranteed demand. The benefit is a capability of the software; business impact has not been measured.",
        "Explain what the system must do and why. Requirements should be understandable, testable, and linked to user needs.": "This section maps each user story to a server-visible requirement. Table 2.2 covers 27 implemented feature groups; Table 2.3 assigns one verifiable functional requirement to each story. Detailed controllers, models, and automated/manual tests are cross-referenced in the companion inventory and evidence map.",
        "Use this format: As a [type of user], I want [an action or feature], so that [benefit].": "The story IDs are stable traceability keys. Priorities indicate the operational importance of the existing workflow, not a future sprint plan. Acceptance criteria are phrased as observable application behavior.",
        "Use diagrams and short explanations to show how the solution is structured and how users interact with it.": "Figures 3.1–3.5 summarize the deployed-code architecture, order workflow, role use cases, core relational model, and AI request sequence. Hosting infrastructure is intentionally marked as unknown because the repository contains no production deployment record.",
        "Architecture overview:": "The production code path is an ASP.NET Core MVC application with Razor views, controller actions, JSON endpoints, scoped domain services, EF Core 10, and SQL Server. Provider adapters call PayPal, Google AI, NVIDIA endpoints, SMTP, and local Ollama/ONNX components when configured. Static preview mode uses a separate preview controller and browser-side assets.",
        "Workflow explanation:": "A buyer chooses a listing, adds a quantity or whole lot, and submits checkout. The server validates listing and stock rules. PayPal orders are created and captured through a server adapter and verified against the stored expected amount and currency; cash on delivery follows an alternate pending-payment path. Order, line-item, payment, inventory movement, and later shipment records are stored in SQL Server. Figures 3.2 and 3.5 show the process and provider boundary.",
        "Database overview:": "StockMindDb exposes 53 EF Core DbSets. The domain includes users and roles, seller profiles and locations, products and listings, carts and orders, payments and shipments, moderation, AI conversation records, inventory, commission ledger entries, monthly statements, settlements, support, and settings. The report table lists each DbSet, its key field(s), scalar fields with CLR types, and navigation references. Views/projections and photo/support records are marked where relevant.",
        "Design approach:": "Razor pages share public, seller, and administrator layouts. The current interface uses StockMind navy/purple surfaces, reusable cards and tables, and a browser-persisted English/Arabic direction and system/light/dark theme mode. Navigation and forms are server-generated; responsive behavior is implemented in the stylesheets, but no automated viewport/accessibility audit was found. Static PreviewAssets pages are explicitly a localStorage-based visual preview.",
        "Security approach:": "Cookie authentication is wired through ASP.NET Core; actions use role/ownership authorization. A global anti-forgery filter protects MVC actions, session cookies are HttpOnly and SameSite=Lax, and production enables HTTPS redirection/HSTS. The code adds no-sniff, frame, and referrer headers and stricter non-caching CSP on delivery evidence pages. Password recovery uses generic notices, hashed random tokens, expiry, and one-time use. Delivery evidence has encryption, canonicalization, integrity checks, OTP limits, and admin mediation. PayPal capture is verified server-side. Deployment, key rotation, external security testing, and production headers/configuration remain unverified.",
        "Describe the solution that was actually built. Focus on important technical decisions and demonstrate the working features.": "The module table is scoped to code present in the working tree. Status is Partial where an external provider, database migration, user sign-off, automated UI evidence, or deployment step remains environment-dependent. Implementation details cite source files so evaluators can verify each claim.",
        "Technical explanation:": "ASP.NET Core MVC uses controller actions and Razor views with EF Core transactions around commerce and financial state. The customer assistant builds role-aware context, checks guest/user conversation ownership, searches marketplace data, and persists messages/results; provider availability is configuration-dependent. Purchase analysis combines explicit customer demand, recorded sales, costs, budget, margin, and lead time, treating missing evidence as uncertainty. Forecasts use delivered units within the selected historical period; zero/missing sales do not create a confident projection. Whole-lot cart pricing stores one lot as one listing quantity and multiplies by units-per-lot only for the displayed/ordered unit total. Financial entries carry idempotency keys, snapshots, refund links, and statement/receipt status. See `Controllers/`, `Services/`, `Data/`, and `Models/Database/`.",
        "Add screenshots of the real implemented application. Crop them clearly, hide passwords or personal data, and add a caption explaining what each screenshot demonstrates.": "The MVC pages returned HTTP 200 locally for `/Market`, `/Account/Login`, `/home/index.html`, and `/home/about.html` during documentation review. Browser screenshot access was unavailable in this session. The existing `docs/screenshots/03-login.png` shows only the page background and navigation and cannot verify the login form, so it is not used as evidence. The capture list is recorded in `docs/screenshots/README.md` and `DOCUMENTATION_GAPS.md`; the labelled placeholders below need verified team captures before visual sign-off.",
        "Repository URL:": "https://github.com/taimaafreahat4/MasterPeace_mvc.git",
        "Branch / release:": "main; HEAD 8eb3288bba38ed677f0b5848c59b7858730d3727 (18 Dec 2026). The documented working tree also contained 98 modified/untracked entries during review, so this report describes the working tree rather than claiming every documented change is committed.",
        "Show how the team verified that the system works and whether it meets the requirements.": "Automated verification used the repository's xUnit test project and a separate-output build to avoid locking the running Visual Studio application. Results in Table 5.1 are actual: 55 test cases passed, 0 failed. Manual UI test cases are marked Not run because role-specific demo credentials and a browser automation surface were unavailable. `docs/_work/test-results.txt` records the exact commands and result.",
        "Testing approach:": "Test project: `Tests/StockMind.PasswordRecovery.Tests/StockMind.PasswordRecovery.Tests.csproj`, .NET 10, xUnit 2.9.3, ASP.NET Core MVC TestServer 10.0.15. Test command: `dotnet test .\\Tests\\StockMind.PasswordRecovery.Tests\\StockMind.PasswordRecovery.Tests.csproj --no-restore --output C:\\Temp\\StockMindTestOutput --logger \"console;verbosity=normal\"`. Build command: `dotnet build .\\StockMind.csproj --no-restore --output C:\\Temp\\stockmind-compile-check`. Automated coverage includes account recovery, delivery security, purchase decisions, forecast ranges, assistant context, photo focus, whole-lot pricing, and store reports. No browser E2E project or CI run is present. Manual rows remain Not run.",
        "Feedback method:": "No interview, survey, stakeholder review, or real user feedback artifact was found in source-controlled documentation. This section therefore records no user research result.",
        "Key findings:": "[TO BE CONFIRMED BY TEAM: provide the actual user-feedback method, date, participant count, anonymized findings, and resulting changes, or state that no sessions were conducted.]",
        "Explain how the team planned, organized, and delivered the project.": "Git history shows feature work across marketplace, seller tools, AI, delivery, and finance. This is repository-history evidence only; it does not prove a formal Scrum process, sprint dates, or the work of every team member.",
        "Methodology:": "No formal project-method document was found. Repository history contains incremental feature commits and merges from 4–18 December 2026. The report describes this as iterative repository development, not as a verified Scrum cadence.",
        "Contribution summary:": "Git history attributes recent commits to Taimaa / taimaafreahat4. This alone is not a complete team-contribution record and may represent a shared account. The team must confirm names, roles, and contributions before submission.",
        "Live application URL:": "[TO BE CONFIRMED BY TEAM: production or evaluator demo URL; state if no hosted environment exists]",
        "Deployment platform:": "[TO BE CONFIRMED BY TEAM: hosting provider, runtime, database hosting, deployment workflow, and environment name]",
        "Do not include real passwords or sensitive credentials in a public report. Use temporary demo credentials or provide them securely to the evaluator.": "No demo accounts or passwords are included. Create evaluator accounts through the controlled provisioning workflow and deliver credentials separately using the team's approved private channel. Never copy secrets into this report.",
        "Conclusion:": "The repository contains a substantial multi-role marketplace and inventory platform with server-persisted commerce, administration, AI-assisted workflows, forecasting, delivery evidence, and ledger-backed seller finance. The automated suite passed 55/55 cases. The main remaining submission work is human-owned identity/deployment information and real, privacy-safe screenshots and manual demonstration evidence.",
        "Lessons learned:": "The implementation shows that commerce state, inventory, payment confirmation, and accounting require server-side validation and idempotent updates. Test coverage made security properties and edge cases visible. Provider-backed AI and payments must be documented as conditional on configuration; deterministic business rules should remain independently testable.",
        "List sources used and include supporting material that helps the evaluator understand the project.": "Official framework and provider documentation is listed in Section 9.1. The appendices point to the exhaustive route/entity/config inventory, claim-to-source evidence map, test output summary, diagram sources, and screenshot requirements stored beside this report.",
    }
    for p in list(doc.paragraphs):
        text = p.text.strip()
        for prefix, value in paragraphs.items():
            if text.startswith(prefix):
                set_paragraph(p, value)
                break

    # Keep all template sections, replace instructional lists, and use explicit team-owned gaps.
    list_replacements = {
        "[Objective 1]": "Provide one role-aware platform for approved marketplace discovery, purchase, and fulfillment.",
        "[Objective 2]": "Give sellers inventory, purchase evidence, demand, and surplus workflows that expose inputs and uncertainty.",
        "[Objective 3]": "Reconcile eligible product sales, commission, seller earnings, refunds, and settlements through server-side ledger records.",
        "[Objective 4]": "Protect account, delivery, payment, and moderation operations with role-aware validation and traceable state.",
        "[Insert a system architecture diagram here]": "This code-derived component view shows request, business, persistence, and optional provider boundaries; hosting is not identified.",
        "[Insert flowchart / activity diagram here]": "Checkout paths diverge by payment choice and converge after server-side verification.",
        "[Insert relevant UML diagrams and explain each one]": "Figures 3.3–3.6 show role use cases, authentication, payment capture, and AI request boundaries. Figure 3.7 summarizes the core ERD; detailed entity fields are in Table 3.1.",
        "[Insert ERD – Entity Relationship Diagram here]": "The core business relationships are shown; exhaustive entity fields are listed in Table 3.1.",
        "[Insert wireframes, mockups, or prototype screens here]": "Navigation and page groups follow MVC routes; route-specific UI screenshots are listed as required captures because browser screenshot automation was unavailable.",
        "[Prerequisites and software versions]": ".NET SDK 10.0.x; SQL Server; PowerShell; `sqlcmd` where using SQL scripts. Exact installed SDK in review environment was 11.0.101; test host runtime reported .NET 10.0.16.",
        "[Clone or download the repository]": "Clone `https://github.com/taimaafreahat4/MasterPeace_mvc.git`, then enter the repository folder. The current branch is `main`.",
        "[Install dependencies]": "Run `dotnet restore .\\StockMind.csproj`, then build with `dotnet build .\\StockMind.csproj`. The main project uses the package versions in Table 4.1.",
        "[Configure environment variables]": "Configure `ConnectionStrings:StockMind`, `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret`, `PasswordRecovery:PublicOrigin`, `Smtp:*`, `CustomerAI:*`, `Ollama:*`, `JoPacc:*`, and `PayPal:*` through User Secrets or environment variables. `appsettings.Local.example.json` shows names and placeholders; never commit real values.",
        "[Set up and migrate the database]": "Provision SQL Server and apply the repository migrations/scripts for the intended environment. Review `Program.cs` prepare commands and `Database/` scripts first; do not assume the committed backup is present. Latest seller commission migration is `20261222171429_AddSellerCommissionPayPalPayment`.",
        "[Run the application]": "Run `dotnet run --project .\\StockMind.csproj` with a valid database and local configuration. To review the static UI only, use the `Preview (no database)` launch profile at `http://localhost:5297`; PreviewAssets does not persist server records.",
        "[Achievement 1]": "Buyer, seller, administrator, and public workflows are present as ASP.NET Core MVC routes and views.",
        "[Achievement 2]": "Order, inventory, delivery evidence, financial statement, and commission workflows use explicit persisted records and validation.",
        "[Achievement 3]": "The available automated suite passed 55 test executions across security, commerce, forecasting, assistant, and reporting scenarios.",
        "[Author / Organization, title, publication date, URL, access date]": "Microsoft, ASP.NET Core MVC overview, .NET 10 documentation, accessed 22 Dec 2026 — https://learn.microsoft.com/aspnet/core/mvc/overview?view=aspnetcore-10.0",
        "[Technical documentation / API reference]": "See the remaining references in Section 9.1 and the exact dependencies in `StockMind.csproj` and the test project file.",
        "Additional diagrams or detailed technical specifications": "`docs/diagrams/src/` contains Mermaid sources; `docs/diagrams/png/` contains rendered PNGs. `docs/_work/INVENTORY.md` provides routes, entities, configuration, roles, and business rules.",
        "Additional test evidence": "`docs/_work/test-results.txt` records the actual test/build commands and results; automated method inventory and manual Not run cases are in Table 5.1.",
        "Survey or interview questions (without personal or sensitive data)": "No research artifact was found. Do not imply a survey or interview occurred.",
        "Relevant configuration examples (remove secrets and credentials)": "`appsettings.Local.example.json` includes placeholder values only; `DOCUMENTATION_GAPS.md` lists team-owned configuration/deployment inputs.",
    }
    for p in list(doc.paragraphs):
        text = p.text.strip()
        for prefix, value in list_replacements.items():
            if text.startswith(prefix):
                set_paragraph(p, value)
                break

    # Insert diagrams at their template anchors and add numbered captions/explanations.
    diagram_placeholders = [
        ("This code-derived component view", "architecture.png", 6.55),
        ("Checkout paths diverge", "purchase-flow.png", 6.55),
        ("Figures 3.3–3.6", "use-cases.png", 6.55),
        ("The core business relationships are shown;", "data-model.png", 6.55),
    ]
    for prefix, file_name, width in diagram_placeholders:
        para = find_paragraph(doc, prefix)
        picture = add_picture_after(para, DIAGRAM_PNG/file_name, width)
        if prefix.startswith("Figures 3.3"):
            cap = add_caption_after(picture, "Figure 3.3 — Role use cases. The diagram groups public, buyer, seller, and admin actions by the authorization boundary.")
            auth_img = add_picture_after(cap, DIAGRAM_PNG/"auth-sequence.png", width)
            cap_auth = add_caption_after(auth_img, "Figure 3.4 — Authentication sequence. The reset path uses an expiring, hashed, one-time token; the response avoids revealing whether an account exists.")
            picture2 = add_picture_after(cap_auth, DIAGRAM_PNG/"purchase-sequence.png", width)
            cap2 = add_caption_after(picture2, "Figure 3.5 — PayPal checkout sequence. PayPal results are checked server-side before the order/payment state is committed.")
            picture3 = add_picture_after(cap2, DIAGRAM_PNG/"ai-flow.png", width)
            add_caption_after(picture3, "Figure 3.6 — AI assistant sequence. The service checks conversation scope and uses catalog context before showing a response or seller draft.")
        else:
            descriptions = {
                "architecture.png": "Figure 3.1 — System component view. MVC controllers and application services separate web requests from SQL Server and optional external providers.",
                "purchase-flow.png": "Figure 3.2 — Purchase activity. COD and PayPal paths have different confirmation steps and join only after their respective server-side state is recorded.",
                "data-model.png": "Figure 3.7 — Core ERD. The financial entities link eligible seller sales to period statements and settlement records.",
            }
            add_caption_after(picture, descriptions[file_name])

    ui_para = find_paragraph(doc, "Navigation and page groups follow MVC routes")
    ui_img = add_picture_after(ui_para, DIAGRAM_PNG/"navigation.png", 6.35)
    add_caption_after(ui_img, "Figure 3.8 — Navigation groups. These are route families, not a substitute for the missing route-specific UI screenshots.")

    # Rebuild content tables using existing template table styles.
    tables = doc.tables
    if len(tables) != 23:
        raise RuntimeError(f"unexpected template table count after guidance removal: {len(tables)}")
    set_table(tables[2], [["User type", "Needs / goals", "How Stock Mind supports them"],
        ["Visitor", "Discover stores and products; understand offer terms.", "Public home/about/help, marketplace search/filter, product and store pages; registration entry."],
        ["Buyer", "Compare listings, place orders, pay, track, and keep invoice/feedback records.", "Cart, checkout (COD/configured PayPal), invoices, order tracking, notifications, profile and feedback."],
        ["Seller", "Publish stock, serve orders, analyze buying and demand, manage finance.", "Seller dashboard, products/listings, branch inventory, analysis, forecast, surplus, subscriptions, messages and statements."],
        ["Administrator", "Protect marketplace quality and reconcile operations.", "Users/sellers/products/feedback, orders, delivery evidence, support, reports, statement/refund and settings workflows."]])
    set_table(tables[3], [["Stakeholder", "Role / interest", "Involvement evidenced in repository"],
        ["Buyer / marketplace user", "Find suitable stock and complete orders.", "Buyer controller/views, cart/order/payment/feedback models and tests."],
        ["Seller / store owner", "Publish inventory, fulfill orders, review AI/finance tools.", "Seller controllers/views, listings, inventory, subscriptions, statements and tests."],
        ["Administrator", "Moderate content, resolve delivery/support issues, review finance.", "Admin, delivery, store report and communication controllers/views."],
        ["External provider operators", "Provide credentials, endpoint availability and account configuration.", "PayPal, Google AI, NVIDIA, SMTP, SQL Server, optional local Ollama/ONNX model."],
        ["Project team / evaluator", "Own acceptance, identity, deployment, and demonstration evidence.", "Names, supervisor, cohort, live URL and review artifacts are not present; see gaps."]])
    story_rows = [["ID", "User story", "Priority", "Acceptance criteria"]] + [list(x) for x in US]
    set_table(tables[4], story_rows)
    set_table(tables[5], [["ID", "Requirement", "Priority", "Related user story / verification"]] +
        [[id, text, "High" if id not in ("FR-13","FR-16","FR-18","FR-19","FR-24","FR-25","FR-27") else "Medium", f"{us}; TC-M{int(id[-2:]):02d}; see code evidence map"] for id,text,us in FR])

    nfr = [
        ("Performance", "No production latency or throughput measurements are checked in. Customer AI calls use configured timeouts; local AI and image model operations also have request timeouts and cancellation paths. Load testing is still required."),
        ("Security", "Role/ownership authorization, global anti-forgery validation, protected password-reset tokens, delivery evidence integrity, provider capture checks, session cookie flags, rate limiting, and security headers are visible in code/tests."),
        ("Usability / accessibility", "English and Arabic document direction plus theme modes persist in the browser. Label/contrast/screen-reader conformance has not been audited or measured."),
        ("Compatibility", "Razor/HTML/CSS/JavaScript are browser-based; supported browser/device matrix and mobile screenshot verification are not documented."),
        ("Reliability", "Provider calls have timeouts/error handling and account/AI/photo/delivery rate limits. No uptime SLO or production monitoring evidence was found."),
        ("Maintainability", "Controllers, services, data models, views, and tests are separated into solution folders; 36 automated test methods are present."),
        ("Privacy", "Guest/customer conversation ownership is checked and upload limits are configured. Retention and production privacy review require team confirmation."),
    ]
    nfr_anchor = find_paragraph(doc, "Performance:")
    for i, (label, body) in enumerate(nfr):
        p = nfr_anchor if i == 0 else insert_paragraph_after(last_nfr._p, "", "List Bullet")
        set_paragraph(p, f"{label}: {body}", f"{label}:")
        last_nfr = p

    # Six fully-specified workflows in the use-case section.
    uc_table = tables[6]
    first_uc = [
        ["Item", "UC-01 — Register, sign in, or recover password"],
        ["Primary actor", "Visitor; Buyer or Seller after registration."],
        ["Preconditions", "Registration role is supported; login account is active; password-recovery email service is configured when delivery is required."],
        ["Main flow", "Open register/login; submit validated identity and password; server hashes credentials and issues a role-aware cookie. For recovery, submit an email, receive a generic notice, open the latest reset link, and set a policy-compliant password."],
        ["Alternative / error flow", "Invalid email/password/role is rejected. Known and unknown emails receive the same notice. Missing, wrong, expired or reused token cannot change a password; SMTP failure is handled without exposing account existence."],
        ["Postconditions", "Authenticated session is created, or password is updated once and prior reset token/session is invalidated."],
        ["Related stories / evidence", "US-02, US-03; AccountController and PasswordRecoveryIntegrationTests."],
    ]
    set_table(uc_table, first_uc)
    remaining_ucs = [
        ("UC-02 — Place and pay for an order", ["Buyer (seller may purchase from another store)","Cart has available listings and valid delivery data.","Open an approved listing; choose unit quantity or one whole lot; review cart; validate checkout; choose COD or PayPal; persist order and payment state.","Stock/price changed, malformed address, provider unavailable or PayPal amount/currency mismatch.","Order/items/payment and stock movement are saved; buyer can open tracking and invoice.","US-05–US-07; CartController, OrdersController and WholeLotPricingTests."]),
        ("UC-03 — Submit and approve a product", ["Seller; Administrator","Seller is authorized and supplies valid product/photo/offer information.","Seller creates a product/listing; server validates fields and image; item enters pending review; administrator approves or rejects with reason.","Invalid photo, permission failure, provider unavailable during optional draft, or rejection decision.","Approved active listing is public; pending/rejected items remain private or editable.","US-09–US-10, US-20–US-21; SellerController and AdminController."]),
        ("UC-04 — Seller purchase and demand analysis", ["Seller","Seller owns the selected product/store; records or user inputs are available.","Select product/branch/period; read available inventory and delivered sales; enter budget/cost/lead-time evidence for purchase analysis; review recommendation and range.","No history, no budget, late stock arrival, loss-making order, or local/provider AI unavailable.","Report identifies evidence, missing data and scenario limits; it does not promise a sale.","US-14–US-16; PurchaseController, DemandForecastService, SurplusController and test classes."]),
        ("UC-05 — Admin moderation and delivery review", ["Administrator; authorized Buyer/Seller","Admin is authenticated; product/order/delivery evidence exists.","Review moderation queue; record decision; for delivery, issue/verify OTP and evidence; mediate a flagged exception when needed.","Wrong/expired/reused OTP, lock/rate limit, tampered evidence, unauthorized user.","Auditable moderation/delivery state is stored and exposed to authorized participants.","US-20–US-22; AdminController, DeliveryController and DeliveryTests."]),
        ("UC-06 — Commission settlement and reporting", ["Seller; Administrator","Eligible ledger entries exist; PayPal and conversion settings are configured.","Seller reviews monthly statement and outstanding commission; prepares one PayPal batch; server verifies capture and allocates settlement; administrator filters report, records refund or finalizes statement.","Provider unavailable, duplicate retry, balance change, refund, incomplete capture or amount/currency mismatch.","Payment batch/receipt reconcile with statement; report reflects selected period and status.","US-11–US-12, US-23, US-27; SellerFinanceController, StoreReportsController and financial records."]),
    ]
    anchor = uc_table._tbl
    for title, values in remaining_ucs:
        h = insert_paragraph_after(anchor, title, "Heading 3")
        new_table = doc.add_table(rows=1, cols=2)
        set_table(new_table, [["Item", title]] + [[label, value] for label,value in zip(["Primary actor", "Preconditions", "Main flow", "Alternative / error flow", "Postconditions", "Related stories / evidence"], values)])
        new_table._tbl.getparent().remove(new_table._tbl)
        h._p.addnext(new_table._tbl)
        anchor = new_table._tbl

    # ERD inventory merges partial class files and includes all EF DbSets.
    scan = (WORK / "repo_scan.txt").read_text(encoding="utf-8").splitlines()
    start = scan.index("# Database DbSets")
    end = scan.index("# Entity classes and properties")
    dbset_rows = [line.strip() for line in scan[start+1:end] if line.strip()]
    entity_start = scan.index("# Entity classes and properties")
    test_start = scan.index("# Tests")
    by_entity = defaultdict(list)
    entity_file = {}
    for line in scan[entity_start+1:test_start]:
        parts = line.split(" | ")
        if len(parts) != 3:
            continue
        file, name, prop_text = parts
        entity_file.setdefault(name, file)
        by_entity[name].extend(x.strip() for x in prop_text.split(", ") if x.strip())
    purposes = {
        "Address":"Saved buyer/seller delivery address", "AdvisorAnalysis":"Seller purchase evaluation and evidence", "AuditLog":"Sensitive action history", "Cart":"Buyer cart", "CartItem":"Selected listing and quantity", "Category":"Product taxonomy", "Favorite":"Saved listing", "Inventory":"Aggregate product stock", "InventoryMovement":"Stock changes and references", "SellerLocation":"Seller branch", "ProductLocationInventory":"Per-branch stock", "SellerProductComplement":"Seller-confirmed complementary products", "SellerBundleDraft":"Draft bundle offer", "Listing":"Public offer and unit/lot terms", "ModerationAction":"Admin review decision", "Notification":"User notifications", "Order":"Buyer order and delivery address snapshot", "OrderItem":"Listing and sale snapshot", "Payment":"Order/subscription payment record", "PlanFeature":"Subscription feature", "Product":"Seller catalog item and moderation state", "ListingPhoto":"Photo-analysis/draft bytes", "ProductImage":"Stored product image reference", "RecommendationAnalysis":"Seller surplus analysis", "Review":"Order-item feedback and moderation", "Role":"Authorization role", "SellerProfile":"Seller storefront/account extension", "Shipment":"Seller/order fulfillment", "ShipmentEvent":"Shipment status history", "SiteFeedback":"Public/site/order feedback", "SiteSetting":"Admin-managed site setting", "Subscription":"Seller plan period and payment relation", "SubscriptionPlan":"Plan metadata and price", "SupportTicket":"Customer/admin support request", "User":"Identity, role and account state", "UserPreference":"Notification choices", "MarketplaceCommissionEntry":"Append-only eligible sale/refund commission ledger", "MonthlyFinancialStatement":"Monthly seller sales/commission balance", "SettlementReceipt":"Recorded/confirmed commission receipt", "CommissionPaymentBatch":"Aggregated seller PayPal commission payment", "SellerConversation":"Seller/admin support thread", "SellerConversationMessage":"Message in seller/admin thread", "VwHomeFeedback":"Read-only home feedback projection", "VwPublicListing":"Read-only public listing projection", "RegistrationProfile":"Registration name/photo profile", "GoogleAccountLink":"External Google identity link", "PasswordResetToken":"Hashed, expiring account reset token", "CustomerAIConversation":"Guest/user-scoped assistant conversation", "CustomerAIMessage":"Assistant/user chat turn", "CustomerAIAttachment":"Validated uploaded media metadata", "CustomerAIProductResult":"Ranked catalog result for an answer", "CustomerAIGeneratedImage":"Generated image metadata and storage key", "CustomerAIFeedback":"Assistant answer rating/comment",
    }
    entity_table_rows = [["DbSet / entity", "Purpose and key", "Scalar properties and CLR types", "Navigation / relationship fields"]]
    for record in dbset_rows:
        name = record.split(":",1)[1].strip()
        name = name.split(".")[-1]
        props = by_entity.get(name, [])
        scalar=[]; nav=[]
        for x in props:
            prop_name = x.split(":",1)[0]
            if "ICollection<" in x or prop_name in {"User","Seller","Product","Category","Listing","Order","Cart","Inventory","Message","Conversation","Photo","Features","Plans","Feedback","Subscription","Payments"}:
                nav.append(x)
            else:
                scalar.append(x)
        pk = "Keyless/projection" if name.startswith("Vw") else next((x for x in scalar if x.split(":",1)[0] in (name+"Id","Id","UserId","Subject","SettingKey","FeatureId","PlanId","EventId","FeedbackId","ListingId","MovementId","AnalysisId","RecommendationId","ActionId","ReceiptId","ConversationId","MessageId","AttachmentId","ResultId","GeneratedImageId")), scalar[0] if scalar else "See source")
        purpose = purposes.get(name, "Repository data model")
        entity_table_rows.append([name, f"{purpose}. Key: {pk}.", "; ".join(scalar) or "No scalar field listed in scanner.", "; ".join(nav) or "No navigation reference in scanner."])
    set_table(tables[7], entity_table_rows)

    integrations = [
        ["Integration / route group", "Purpose", "Request / data boundary", "Status"],
        ["SQL Server + EF Core", "Persist accounts, inventory, orders, moderation, AI records and finance", "EF Core queries/transactions; configured by `ConnectionStrings:StockMind`", "Implemented; DB availability/migrations are environment-dependent"],
        ["PayPal Orders v2", "Marketplace checkout, seller subscription checkout, seller commission batch", "Server creates/captures orders; verifies status, amount, currency and references", "Implemented behind `PayPal:*` configuration"],
        ["JoPACC sandbox adapter", "Subscription payment sandbox integration", "Configured `JoPacc:BaseUrl` and credentials/status", "Partial / optional sandbox configuration"],
        ["Customer AI: Gemini", "Chat, multimodal/voice capabilities, photo comparison when configured", "`CustomerAI:Gemini:*`; OpenAI-compatible Gemini endpoint", "Implemented, provider key required"],
        ["Customer AI: NVIDIA Nemotron / FLUX", "Chat fallback and generated images", "`CustomerAI:Nemotron:*`, `CustomerAI:Flux:*`", "Implemented, provider key required"],
        ["Local Ollama", "Seller analysis/surplus model support", "Loopback-only `Ollama:BaseUrl` and configured model", "Implemented, local runtime/model required"],
        ["ONNX U2Net + SkiaSharp", "Product photo enhancement/background processing", "Validated still-image bytes; model hash/size checked; local model downloaded if missing", "Implemented with model download/runtime dependency"],
        ["SMTP / MailKit", "Password recovery and delivery messages", "`Smtp:Host`, `Port`, `EnableSsl`, `Username`, `Password`, `From`", "Implemented, SMTP account required"],
        ["Google OAuth", "External account sign-in/link", "`Authentication:Google:ClientId/ClientSecret`; external callback", "Implemented when registered credentials and redirect URI are configured"],
        ["QuestPDF", "Forecast and purchase-analysis PDF reports", "Server-side PDF document generation", "Implemented"],
        ["QR code library", "Generate encoded verification/record references", "QRCoder assembly; no third-party QR service", "Implemented in-process"],
        ["Customer AI HTTP API", "Chat/status/media/conversation/feedback endpoints", "See exact route table below; owner scope enforced in service", "Implemented with provider availability caveat"],
        ["Maps / hosted storage / CI/CD", "External map API, cloud file store and deployment pipeline", "No production integration/configuration evidence found", "Not evidenced / out of scope for this repository review"],
    ]
    set_table(tables[8], integrations)
    set_table(tables[9], [
        ["Layer", "Technology / exact version", "How it is used"],
        ["Runtime / server", ".NET 10 target; ASP.NET Core MVC; SDK in review 11.0.101", "Server-rendered Razor, controllers, middleware, authentication and APIs."],
        ["Frontend", "Razor, HTML, CSS, JavaScript; no SPA package manifest", "Marketplace, buyer, seller, admin and preview interface."],
        ["Data", "EF Core / SQL Server provider 10.0.15; SQL Server", "Relational data access and schema migrations."],
        ["Payments / email", "PayPal Orders v2 adapter; JoPACC adapter; MailKit 5.0.0", "Provider-mediated payment capture and SMTP delivery, configuration required."],
        ["AI / image / PDF", "Microsoft.ML.OnnxRuntime 1.32.0; SkiaSharp 3.119.2; QuestPDF 2026.9.2; QRCoder 1.7.0", "Photo enhancement, image processing, PDF reporting and QR generation."],
        ["Testing", "xUnit 2.9.3; MVC TestServer 10.0.15; Test SDK 17.14.1; VS runner 3.1.5", "Automated test suite in `Tests/StockMind.PasswordRecovery.Tests`."],
        ["Repository / DB tooling", "Git; dotnet-ef tool manifest 10.0.14; Visual Studio project files", "Version control, migrations and local development."],
        ["Deployment", "Unknown", "No hosting provider, production URL, container or release workflow was evidenced."],
    ])
    modules = [
        ("Public home, navigation, policy and help pages","Visitor","Implemented"),
        ("Marketplace search, category filters, details and favorites","Visitor / Buyer","Implemented"),
        ("Registration, role login, Google sign-in and password recovery","Visitor / Buyer / Seller","Implemented; providers/config required"),
        ("Buyer cart, whole-lot quantity and checkout","Buyer / Seller as buyer","Implemented; exact rules covered by tests"),
        ("PayPal and cash-on-delivery order payment","Buyer / Seller as buyer","Implemented; PayPal requires configuration"),
        ("Invoices, order details, tracking, reviews and feedback","Buyer / Seller / Admin","Implemented"),
        ("Seller profile, locations, inventory and listings","Seller","Implemented"),
        ("Product photo focus and enhancement","Seller","Implemented; model and optional Gemini provider needed"),
        ("Seller AI purchase decision and analysis report","Seller","Implemented; local/provider configuration required"),
        ("Demand forecast and downloadable PDF","Seller","Implemented; evidence is historical delivered units"),
        ("Surplus complements, bundles and transfer review","Seller","Implemented; seller confirmation required"),
        ("Customer AI catalog chat, image, voice and draft flows","Visitor / Buyer / Seller","Partial by configuration; draft awaits seller review"),
        ("Seller subscriptions and subscription history","Seller / Admin","Implemented; PayPal/JoPACC/manual review paths depend on configuration"),
        ("Seller financial statements and grouped commission PayPal settlement","Seller","Implemented; PayPal and rate configuration required"),
        ("Admin users, stores, products and feedback moderation","Admin","Implemented"),
        ("Admin order, delivery OTP/evidence and shipment operations","Admin / Buyer / Seller","Implemented; database receipt schema must be applied"),
        ("Admin store reports, refunds, monthly statements and receipts","Admin","Implemented; ledger-backed"),
        ("Admin support/messages/settings","Admin / Seller","Implemented"),
        ("Static PreviewAssets UI","Visitor / demo roles","Partial preview only; browser localStorage, no MVC DB persistence"),
    ]
    set_table(tables[10], [["Module / feature", "Main user", "Implementation status"]] + [list(x) for x in modules])

    # Automated inventory and manual acceptance cases; manual results are explicitly not run.
    test_lines = [x for x in scan[scan.index("# Tests")+1:scan.index("# View files")] if " | " in x]
    test_rows = [["Test ID", "Feature / scenario", "Steps / test data", "Expected result", "Actual result", "Status"]]
    for idx,line in enumerate(test_lines,1):
        parts=line.split(" | ")
        file,kind,method=parts[0],parts[1],parts[2]
        pretty=re.sub(r"(?<!^)(?=[A-Z])"," ",method)
        topic=Path(file).stem.replace("Tests","")
        test_rows.append([f"TC-A{idx:02d}", f"{topic}: {pretty}", f"Execute `{method}` in the xUnit project; {kind.lower()} inputs are defined in source.", "Assert the expected security, pricing, forecast, provider or reporting behavior named by the test.", "PASS; suite reported all 55 test executions successful.", "PASS"])
    manual = [
        ("US-01","Open `/Market`, search a known active listing, open its details.","Matching approved active offer and correct seller/price/availability."),
        ("US-02","Register buyer and seller using non-production test data; sign in and try a role mismatch.","Correct role gets access; invalid state/role is rejected."),
        ("US-03","Request reset for known and unknown email; use valid, expired and reused reset tokens.","Generic response; valid token works once; other tokens are refused."),
        ("US-04","Search by name/category, filter and sort; open details.","Result set and detail fields match the filters/listing."),
        ("US-05","Add a unit offer and whole-lot offer; change cart quantity and remove item.","Line units and amounts follow listing rules; lot price is applied once per lot."),
        ("US-06","Checkout test cart with COD, then PayPal sandbox; use mismatched provider amount if sandbox harness supports it.","Order and payment status persist; mismatch is not marked paid."),
        ("US-07","Open own order invoice/tracking; attempt another user's order; submit feedback after delivery.","Owner can access; cross-owner denied; feedback state recorded."),
        ("US-08","Edit seller profile and create/update branch; inspect branch inventory.","Seller-owned profile/location saved; another seller cannot modify it."),
        ("US-09","Submit valid product/photo then inspect admin queue; approve and reject separate test items.","Pending products hidden; moderation decision and reason recorded."),
        ("US-10","Create unit and whole-lot listings; buy one lot and compare item, line and subtotal.","Quantity represents configured units per lot and total is not double multiplied."),
        ("US-11","Generate a statement with paid/delivered entries and open seller report.","Net sales, commission, earnings and outstanding reconcile to source ledger."),
        ("US-12","With PayPal sandbox, prepare and capture a commission payment; refresh/retry capture.","One verified batch settles the outstanding amount idempotently."),
        ("US-13","Review plans; run configured payment and manual review path in sandbox.","Subscription status changes only after verified payment/approval."),
        ("US-14","Analyze purchase with known costs, budget, lead time, no-history and confirmed-demand cases.","Explanation reflects inputs and does not infer zero demand from missing history."),
        ("US-15","Select 7/30/60/90 days for product with delivered units; then select no-sales product.","Expected units/range use selected history; missing/zero data remains non-confident."),
        ("US-16","Review complementary/bundle/transfer proposal, edit and confirm/cancel.","Stock changes only after the explicit seller confirmation."),
        ("US-17","Ask product/store/outfit questions as guest and buyer; request another user's order info.","Catalog links are grounded and private order data is not disclosed."),
        ("US-18","Check AI provider status, submit valid/invalid media and exercise unavailable provider.","Valid configured request completes; limits and controlled unavailable errors are shown."),
        ("US-19","Seller opens support thread; reply as seller/admin; try cross-seller thread.","Participants can read/reply; unrelated seller is denied."),
        ("US-20","Admin verifies a seller, changes test user status; attempt as seller.","Admin action works and non-admin request is denied."),
        ("US-21","Approve/reject test product and feedback; open public listing/home.","Decision metadata persists and unapproved content stays private."),
        ("US-22","Run delivery confirmation with valid, reused, expired, incorrect OTP and tampered evidence.","Single-use rules, integrity checks, rate limits and admin mediation apply."),
        ("US-23","Filter reports; record refund; finalize statement; record/confirm settlement.","Ledger totals update once and status audit is consistent."),
        ("US-24","Open support/settings/messages as admin; try admin action as seller.","Role check blocks seller and admin state updates persist."),
        ("US-25","Toggle language/theme, refresh; save notification preferences and re-open.","UI direction/theme persist; account choices load from saved preference."),
        ("US-26","Open invoice for an owned order and another buyer's order; review not-yet-delivered order.","Only authorized invoice and eligible feedback actions are available."),
        ("US-27","Apply report date and status filters; reconcile sales, commission and subscription revenue.","Summary and detail rows use the same selected period and separate revenue types."),
    ]
    for i,(us,steps,expected) in enumerate(manual,1):
        test_rows.append([f"TC-M{i:02d}",f"Manual acceptance — {us}",steps,expected,"Not executed in this review; requires role account/provider/manual UI.","Not run"])
    set_table(tables[11], test_rows)
    obj = [
        ["Objective", "Evidence / result", "Status"],
        ["Role-aware marketplace purchase and fulfillment", "US-01–US-13; MVC controllers and order/shipments models. Automated delivery and whole-lot cases passed; end-to-end UI demo not executed.", "Partially verified: server workflows + automated cases; manual UI not run"],
        ["Seller evidence-based inventory intelligence", "US-14–US-18; purchase/forecast/surplus services and 17 automated feature methods; 55 total suite cases passed.", "Partially verified: code and unit/integration tests; no model accuracy benchmark"],
        ["Ledger-based sales and commission reconciliation", "US-11–US-12, US-23, US-27; financial entities and payment/reporting controllers; StoreReport tests passed.", "Partially verified: tests passed; external sandbox/live reconciliation not run"],
        ["Protect sensitive actions with authorization and validation", "Password reset and delivery suites include expiry, ownership, immutability, rate limit, encryption, and tamper assertions; suite passed 55/55.", "Achieved for automated assertions; production security audit not performed"],
    ]
    set_table(tables[12], obj)
    set_table(tables[13], [["Issue / limitation", "Impact", "Workaround / next action"],
        ["No production host, URL, deployment pipeline or release evidence in repository.","High for evaluation access.","Team supplies verified deployment details or labels the project local-only."],
        ["Provider features depend on secrets, accounts, local Ollama/models and schema preparation.","AI, PayPal, email and some subscription/delivery flows can be unavailable in a fresh environment.","Use user secrets; apply matching migrations; record provider sandbox result without exposing credentials."],
        ["No browser E2E project, real UI screenshot set, accessibility audit, or responsive test output was found.","Manual UX and presentation quality cannot be independently confirmed.","Capture role-specific screens and run keyboard/contrast/mobile checks."],
        ["Forecast and AI recommendations have no measured accuracy benchmark or live user feedback.","No claim can be made about predictive accuracy or business impact.","Collect consented, anonymized ground truth and evaluate forecast error before production claims."],
        ["Local preview mode stores demo state in browser localStorage rather than SQL Server.","Preview actions do not represent persisted MVC production behavior.","Use the DB-backed app for transaction and role demonstrations."],
        ["Template-owner information and formal methodology/sprint records are missing.","Evaluator record remains incomplete.","Complete the yellow placeholders in `DOCUMENTATION_GAPS.md`."],
    ])
    set_table(tables[14], [["Team member", "Role", "Main responsibilities / evidence"],
        ["[TO BE CONFIRMED BY TEAM: full name]", "[TO BE CONFIRMED BY TEAM: project role]", "Git history shows author labels Taimaa / taimaafreahat4 on visible recent commits; team must confirm attribution."],
        ["[TO BE CONFIRMED BY TEAM: other member names or N/A]", "[TO BE CONFIRMED BY TEAM: role or N/A]", "No complete roster or contribution statement found in repository."],
        ["[TO BE CONFIRMED BY TEAM: supervisor name]", "Supervisor / evaluator", "No source evidence of supervisor identity or sign-off."],
    ])
    set_table(tables[15], [["Phase / milestone", "Planned date", "Actual date", "Deliverable / evidence"],
        ["Planning / repository initialization", "[TO BE CONFIRMED BY TEAM: planned date]", "[TO BE CONFIRMED BY TEAM: actual date]", "Project history visible from early commits; initial problem brief not found."],
        ["Analysis and design", "[TO BE CONFIRMED BY TEAM: planned date]", "[TO BE CONFIRMED BY TEAM: actual date]", "Razor workflows, EF data model and analysis rules are present; no dated design review artifact found."],
        ["Implementation", "[TO BE CONFIRMED BY TEAM: planned date]", "04–18 Dec 2026 (derived from recent Git commits)", "Marketplace, AI, seller, delivery and finance work visible in commit history."],
        ["Testing / documentation review", "[TO BE CONFIRMED BY TEAM: planned date]", "22 Dec 2026 (this review)", "55/55 automated test executions passed; report prepared from working tree."],
    ])
    set_table(tables[16], [["Iteration / evidence period", "Goal", "Completed work", "Review / outcome"],
        ["[TO BE CONFIRMED BY TEAM: sprint/iteration 1 and dates]", "[TO BE CONFIRMED BY TEAM: goal]", "[TO BE CONFIRMED BY TEAM: work]", "No sprint review record in repository."],
        ["[TO BE CONFIRMED BY TEAM: sprint/iteration 2 and dates]", "[TO BE CONFIRMED BY TEAM: goal]", "[TO BE CONFIRMED BY TEAM: work]", "Git commit sequence is not proof of sprint planning or review."],
    ])
    set_table(tables[17], [["Challenge / evidence", "How code addresses it", "Lesson grounded in implementation"],
        ["Whole-lot pricing risks multiplying price or quantity more than once.","Listing snapshots store method, lot units and price; `WholeLotPricingTests` checks cart/order calculations.","Represent the offer contract explicitly and test the total at each boundary."],
        ["Delivery confirmation must resist OTP reuse and evidence tampering.","Delivery service canonicalizes/encrypts evidence; OTP attempts expire/lock; tests exercise reuse, salt and tamper cases.","Treat a signature/receipt as protected evidence, not decorative UI."],
        ["Purchase analysis can misread missing history or customer demand.","Purchase decision rules separate unknown from zero and prioritize explicit confirmed demand, cost, budget and timing.","Expose evidence and uncertainty; do not present an estimate as certainty."],
        ["Commission payment can be retried or captured for the wrong amount.","Payment batch, request IDs, amount/currency checks and ledger allocation support idempotent settlement.","External capture and local accounting must reconcile before settlement."],
    ])
    set_table(tables[18], [["Task", "Steps", "Expected outcome"],
        ["Visitor: browse and inspect", "Open Home or Marketplace; search/filter; open listing and seller details.","Available public listing details show offer, quantity and seller information."],
        ["Buyer: register and order", "Create buyer account; add unit/whole lot to cart; review quantities; submit checkout with a configured payment method.","Order confirmation is saved; buyer can open invoice and tracking."],
        ["Buyer/Seller: track and review", "Open own order; check shipment events; submit feedback when eligible.","Owner sees status; feedback enters moderation/visibility workflow."],
        ["Seller: create listing", "Open seller workspace; enter product/offer/photo; submit for moderation; monitor approval state.","Pending item is not public until admin approval."],
        ["Seller: analyze stock", "Select product/branch/period; review delivered-sales basis and free stock; open purchase, forecast or surplus analysis.","Report explains units and evidence; missing data is labeled as uncertainty."],
        ["Seller: pay commission", "Open monthly statements; review outstanding amount; prepare and complete one PayPal commission checkout.","Verified capture is allocated to statement balances; payment history shows receipt."],
        ["Admin: moderate and operate", "Review seller/product/feedback queues; manage orders/delivery; filter store reports and review settlement.","Admin actions save status/reason/timestamps and update reports."],
        ["Admin: support/settings", "Open support or seller messages, reply or change state; update allowed platform settings.","Authorized changes persist; non-admin actions are denied."],
    ])
    set_table(tables[19], [["Role", "Demo username / email", "Access notes"],
        ["Administrator", "[TO BE CONFIRMED BY TEAM: non-production demo admin email]", "Provision through project workflow; send password separately to evaluator."],
        ["Buyer", "[TO BE CONFIRMED BY TEAM: non-production demo buyer email]", "No credentials or seeded-account evidence were included."],
        ["Seller", "[TO BE CONFIRMED BY TEAM: non-production demo seller email]", "Use only a non-production account and synthetic customer/order data."],
    ])
    set_table(tables[20], [["Proposed enhancement", "Expected benefit", "Priority"],
        ["Add authenticated Playwright end-to-end tests and role fixture accounts.","Verify major workflows and screenshots consistently across pages.","High"],
        ["Document/deploy a supported production environment with migrations, backups and monitoring.","Make the application reproducible and evaluable outside the developer machine.","High"],
        ["Run privacy, accessibility, responsive, load and penetration reviews.","Find operational and user-experience issues not covered by current xUnit tests.","High"],
        ["Benchmark forecast and purchase recommendations against consented historical ground truth.","Quantify prediction error, confidence and useful decision outcomes.","High"],
        ["Define provider fallback, model versioning and retention policies for AI/media data.","Improve resilience and clarify user data handling.","Medium"],
        ["Record team roster, formal milestones, user research, and evaluator demo script.","Complete project governance and traceability.","Medium"],
    ])
    glossary = [["Term / abbreviation", "Definition"]] + [
        ["ASP.NET Core MVC","Microsoft web framework used for controllers, Razor views, middleware and routing."],
        ["Buyer / Seller / Administrator","Application roles; a seller account may also use buyer purchase flows where authorized."],
        ["DbSet / EF Core","Entity Framework Core collection used to query or persist a mapped data type."],
        ["Listing","A seller's offer for a product, including unit or whole-lot terms and available quantity."],
        ["Whole lot","One offer unit representing the configured number of product units; the lot price is paid once."],
        ["On hand / reserved / free stock","Stored quantity / quantity held for orders / available quantity after reservations."],
        ["Demand forecast","Historical delivered-sales pace projected over a selected period; not a guaranteed prediction."],
        ["Commission ledger","Transaction entries recording eligible product sales, commission, refunds and seller earnings."],
        ["Statement / settlement receipt","Monthly seller account summary / recorded evidence that commission was paid or received."],
        ["OTP","One-time password used for delivery verification; expires, is attempt-limited, and cannot be reused."],
        ["Anti-forgery token / CSRF","Request validation used to reduce cross-site request forgery against state-changing forms."],
        ["PayPal capture","Provider-confirmed payment step that the server checks against expected amount and currency."],
        ["JOD / USD","Jordanian dinar / United States dollar; PayPal conversion uses configured exchange-rate settings."],
        ["Razor","ASP.NET Core server-side view syntax used to render HTML."],
        ["ONNX / U2Net","Runtime/model format and image segmentation model used by product photo enhancement."],
        ["Preview mode","Static visual demonstration using PreviewAssets; its localStorage data does not persist to the MVC database."],
        ["RBAC","Role-based access control enforced by authentication/authorization policies and controller attributes."],
    ]
    set_table(tables[21], glossary)

    # Add a numbered caption to each table in document order.
    caption_titles = [
        "Table 0.1 — Project information. Yellow cells identify facts the team must supply.",
        "Table 0.2 — Document control and revision record.",
        "Table 1.1 — Target roles and user needs.",
        "Table 2.1 — Operational stakeholders and repository evidence.",
        "Table 2.2 — User stories and acceptance criteria.",
        "Table 2.3 — Functional requirements traced to user stories.",
        "Table 2.4 — UC-01 account registration, sign-in, and recovery.",
        "Table 2.5 — UC-02 order and payment workflow.",
        "Table 2.6 — UC-03 product submission and moderation workflow.",
        "Table 2.7 — UC-04 seller purchase and demand analysis.",
        "Table 2.8 — UC-05 admin moderation and delivery review.",
        "Table 2.9 — UC-06 commission settlement and reporting.",
        "Table 3.1 — All EF Core DbSets with scalar CLR types and navigation references.",
        "Table 3.2 — External providers, route groups, and configuration status.",
        "Table 4.1 — Exact package and platform versions recorded in project files.",
        "Table 4.2 — Implemented modules and environment-dependent status.",
        "Table 5.1 — Automated test methods and manual acceptance tests; manual results remain Not run.",
        "Table 5.2 — Objective outcomes and evidence.",
        "Table 5.3 — Current limitations, impact, and next action.",
        "Table 6.1 — Team responsibilities; incomplete identity fields are highlighted.",
        "Table 6.2 — Timeline based on repository dates and unresolved project dates.",
        "Table 6.3 — Sprint data requires team confirmation.",
        "Table 6.4 — Code-evidenced engineering challenges and lessons.",
        "Table 7.1 — Role-oriented user-guide task flows.",
        "Table 7.2 — Demo account placeholders without passwords.",
        "Table 8.1 — Future work not represented as completed features.",
        "Table 9.1 — Domain and technical glossary.",
        "Table 9.2 — Evaluator sign-off record; intentionally left blank.",
    ]
    if len(doc.tables) != len(caption_titles):
        raise RuntimeError(f"expected {len(caption_titles)} tables for captions; found {len(doc.tables)}")
    for table, title in zip(doc.tables, caption_titles):
        insert_paragraph_before_table(table, title)

    # Screenshot placeholder block: don't fabricate screenshots or expose local profile data.
    shot = find_paragraph(doc, "Figure 4.1:")
    set_paragraph(shot, "Figure 4.1 — Public marketplace [SCREENSHOT REQUIRED: /Market, visitor, light theme].")
    image_placeholder = find_paragraph(doc, "[Insert screenshot here]")
    set_paragraph(image_placeholder, "[SCREENSHOT REQUIRED: capture real MVC route /Market with synthetic data; hide personal data; save under docs/screenshots/].")
    expl = find_paragraph(doc, "Explanation:")
    set_paragraph(expl, "Browser screenshot automation was unavailable in this review. Replace this placeholder with a privacy-safe team capture; do not reuse static PreviewAssets as evidence of a persisted MVC transaction.")
    p = insert_paragraph_after(expl._p, "Figure 4.2 — Buyer cart / checkout [SCREENSHOT REQUIRED: /Cart and /Cart/Checkout, buyer, light and dark/mobile].", "Caption")
    p = insert_paragraph_after(p._p, "[SCREENSHOT REQUIRED: capture cart and checkout from an isolated test buyer account; no real address or payment details.]", "Normal")
    p = insert_paragraph_after(p._p, "Figure 4.3 — Seller dashboard and listing review [SCREENSHOT REQUIRED: /Seller and /Seller/Edit, seller, English/Arabic].", "Caption")
    p = insert_paragraph_after(p._p, "[SCREENSHOT REQUIRED: capture synthetic seller stock and pending listing; include the human review-before-publish state.]", "Normal")
    p = insert_paragraph_after(p._p, "Figure 4.4 — Admin product approvals and store report [SCREENSHOT REQUIRED: /Admin/Products and /StoreReports, admin].", "Caption")
    p = insert_paragraph_after(p._p, "[SCREENSHOT REQUIRED: capture test-only user names and order data; show moderation and period filter.]", "Normal")
    p = insert_paragraph_after(p._p, "Figure 4.5 — Forecast, delivery confirmation and monthly statement [SCREENSHOT REQUIRED: /DemandForecast, /Delivery/Confirm, /SellerFinance].", "Caption")
    p = insert_paragraph_after(p._p, "[SCREENSHOT REQUIRED: capture test data and an authorized role; include mobile view for the forecast or checkout.]", "Normal")
    for old in list(doc.paragraphs):
        if (old.text.strip().startswith("Figure 4.2:") or old.text.strip().startswith("Figure 4.3:")
                or old.text.strip() == "[Insert screenshot here]"
                or old.text.strip().startswith("Explanation:  [What does this screen show?]")):
            remove_paragraph(old)

    # Add reference lists using cited official documentation, with access date.
    ref_items = [
        "Microsoft. ASP.NET Core MVC overview, .NET 10. https://learn.microsoft.com/aspnet/core/mvc/overview?view=aspnetcore-10.0 (accessed 22 Dec 2026).",
        "Microsoft. Entity Framework Core documentation. https://learn.microsoft.com/ef/core/ (accessed 22 Dec 2026).",
        "Microsoft. SQL Server EF Core provider. https://learn.microsoft.com/en-us/ef/core/providers/sql-server/ (accessed 22 Dec 2026).",
        "Microsoft. Anti-request-forgery guidance, .NET 10. https://learn.microsoft.com/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0 (accessed 22 Dec 2026).",
        "Microsoft. Google external authentication in ASP.NET Core. https://learn.microsoft.com/aspnet/core/security/authentication/social/google-logins?view=aspnetcore-10.0 (accessed 22 Dec 2026).",
        "PayPal. Checkout Standard integration. https://developer.paypal.com/platforms/checkout/standard/integrate/ (accessed 22 Dec 2026).",
        "Google AI. Gemini API documentation. https://ai.google.dev/gemini-api/docs (accessed 22 Dec 2026).",
        "NVIDIA. NIM large language model API reference. https://docs.nvidia.com/nim/large-language-models/reference/api-reference (accessed 22 Dec 2026).",
        "MailKit. Official repository and project documentation. https://github.com/jstedfast/MailKit (accessed 22 Dec 2026).",
        "QuestPDF. Getting started and license. https://www.questpdf.com/getting-started.html (accessed 22 Dec 2026).",
        "Microsoft. ONNX Runtime C# getting started. https://onnxruntime.ai/docs/get-started/with-csharp.html (accessed 22 Dec 2026).",
        "QRCoder. Project documentation. https://github.com/Shane32/QRCoder/wiki (accessed 22 Dec 2026).",
        "xUnit. Getting started with xUnit v2. https://xunit.net/docs/getting-started/v2/getting-started (accessed 22 Dec 2026).",
    ]
    ref_heading = find_paragraph(doc, "9.1 References")
    ref_anchor = ref_heading._p
    for item in ref_items:
        p = insert_paragraph_after(ref_anchor, item, "List Bullet")
        ref_anchor = p._p

    # Replace checklist marks only where evidence exists.
    checklist = [
        ("☐  Project title", "☐  Project title is filled; team members, cohort and supervisor details are still required."),
        ("☐  The problem", "☒  The problem, target roles, objectives and evidence-based scope are documented."),
        ("☐  Requirements", "☒  Requirements map to user stories and automated/manual verification IDs."),
        ("☐  System architecture", "☒  System architecture, activity, use case, sequence and core data diagrams are included with source files."),
        ("☐  UI/UX", "☐  Route-specific UI screenshots still require team capture and privacy review."),
        ("☐  Technology stack", "☒  Technology stack and package versions are read from project manifests."),
        ("☐  Test cases", "☒  Automated test outcomes and manual Not run cases are recorded honestly."),
        ("☐  Known issues", "☒  Environment-dependent features and incomplete evidence are listed."),
        ("☐  Repository", "☐  Repository URL and branch are recorded; live demo URL and evaluator account access remain unverified."),
    ]
    for p in list(doc.paragraphs):
        for prefix, value in checklist:
            if p.text.strip().startswith(prefix):
                set_paragraph(p, value)
                break
    # Ensure sign-off table stays blank.
    signoff = tables[22]
    set_table(signoff, [["Evaluation item", "Reviewer notes", "Score / outcome", "Reviewer signature"],
        ["Project documentation and demonstration", "", "", ""],
        ["Technical completeness and evidence", "", "", ""],
    ])

    # Keep page numbering in the footer, as requested by the template checklist.
    footer = doc.sections[0].footer
    fp = footer.paragraphs[0]
    fp.alignment = WD_ALIGN_PARAGRAPH.CENTER
    fp.clear()
    rr = fp.add_run("Stock Mind · Project documentation  |  Page ")
    apply_run(rr, size=8, color=MUTED)
    add_field(fp, "PAGE")
    settings = doc.settings._element
    update = settings.find(qn("w:updateFields"))
    if update is None:
        update = OxmlElement("w:updateFields")
        settings.append(update)
    update.set(qn("w:val"), "true")
    doc.core_properties.title = "Stock Mind Project Documentation"
    doc.core_properties.subject = "Evidence-based software architecture, implementation, and QA documentation"
    doc.core_properties.author = "[TO BE CONFIRMED BY TEAM: documentation owner]"
    doc.core_properties.keywords = "Stock Mind, ASP.NET Core MVC, project documentation"
    out = FINAL / "StockMind_Project_Documentation.docx"
    doc.save(out)
    print(f"Wrote {out}")


if __name__ == "__main__":
    main()
