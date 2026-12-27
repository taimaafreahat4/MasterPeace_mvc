from PIL import Image,ImageDraw,ImageFont
from pathlib import Path
import math
def draw(target):
 target=Path(target)
 F=lambda n:ImageFont.truetype('C:/Windows/Fonts/arial.ttf',n)
 B=lambda n:ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',n)
 def init(title,ht):
  global im,g
  im=Image.new('RGB',(1600,ht),'#f5f7fc');g=ImageDraw.Draw(im)
  g.text((50,32),title,font=B(42),fill='#10264a')
 def box(x,y,s,w=415,h=155,fill='#142b4a',rounding=21):
  g.rounded_rectangle((x-w/2,y-h/2,x+w/2,y+h/2),rounding,fill)
  a,*b=s.split('|')
  g.text((x,y-(len(b)*19)),a,font=B(30),anchor='mm',fill='white')
  for j,l in enumerate(b):g.text((x,y-len(b)*19+40*(j+1)),l,font=F(26),anchor='mm',fill='white')
 def arrow(x,y,X,Y):
  a=math.atan2(Y-y,X-x)
  g.line((x,y,X,Y),fill='#496097',width=5)
  g.polygon([(X,Y)]+[(X-18*math.cos(a+k),Y-18*math.sin(a+k)) for k in [-.48,.48]],fill='#496097')
 def save(n):im.save(target/(n+'.png'))
 init('StockMind   /   Request boundaries',840)
 for i,s in enumerate(['Web browser|Forms and images','MVC controllers|Roles and validation','Business services|Quotes and orders','EF Core 10|SQL Server']):
  box(215+390*i,202,s,349,145,['#10264a','#6238bb','#087a79','#10264a'][i])
  if i:arrow(215+(i-1)*390+175,202,215+i*390-175,202)
 for i,s in enumerate(['PayPal and JoPACC|Payment adapters','SMTP and Google|Mail and sign-in','Gemini and Nemotron|Chat and vision','Ollama and Flux|Local text and images']):
  x=215+i*390
  g.line((995,275,995,371,x,371,x,459),fill='#496097',width=4)
  arrow(x,459,x,482);box(x,555,s,350,145,'#224d80')
 g.text((50,700),'The application also runs ONNX image processing and builds reports with QuestPDF.',font=F(32),fill='#183254')
 g.text((50,756),'External services require their own configuration. SQL Server stores the order and inventory records.',font=F(29),fill='#183254')
 save('architecture')
 init('StockMind   /   Roles and permitted activities',905)
 for i,(role,a,b) in enumerate([('Visitor','Browse public offers','Register or sign in'),('Buyer','Order and track goods','Sign for a delivery'),('Seller','Publish a bundle','Check a quote and forecast'),('Administrator','Moderate products','Review monthly statements')]):
  y=195+i*198
  box(214,y,role,340,112)
  for x,s in [(714,a),(1280,b)]:
   g.ellipse((x-252,y-73,x+252,y+73),fill='#e7e5ff',outline='#6040b5',width=3)
   g.text((x,y),s,font=B(28),anchor='mm',fill='#142b4a')
  g.line((384,y,462,y),fill='#496097',width=4)
  g.line((412,y,412,y+83,1280,y+83,1280,y+73),fill='#496097',width=4)
 save('use-cases')
 init('Checkout   /   Payment and fulfillment',980)
 box(800,155,'Check price, quantity and address',660,96)
 arrow(800,203,800,257)
 box(800,310,'Choose payment method',510,106,'#643aba')
 for x,a,b in [(401,'Cash on delivery','Record pending payment'),(1199,'PayPal','Verify capture and amount')]:
  g.line((800,363,800,397,x,397),fill='#496097',width=5);arrow(x,397,x,443)
  box(x,504,a+'|'+b,615,122,'#087a79')
  g.line((x,565,x,618,800,618),fill='#496097',width=5)
 arrow(800,618,800,655)
 box(800,709,'Record order lines and inventory movements',850,108)
 arrow(800,763,800,812)
 box(800,872,'Track shipment and verify receipt',780,120,'#224d80')
 save('purchase-flow')
 init('Commerce   /   Primary and foreign keys',898)
 for y,names in [(200,['SellerProfile|PK  SellerId|FK  UserId','Product|PK  ProductId|FK  SellerId','Listing|PK  ListingId|FK  ProductId']),(502,['Payment|PK  PaymentId|FK  OrderId','Order|PK  OrderId|FK  BuyerId','OrderItem|PK  OrderItemId|FK  ListingId, OrderId'])]:
  for j,n in enumerate(names):box(255+545*j,y,n,436,172,'#142b4a' if j!=1 else '#5b34ae')
 arrow(473,200,582,200);arrow(1018,200,1127,200);arrow(1345,286,1345,416);arrow(1018,502,1127,502);arrow(582,502,473,502)
 box(800,776,'SellerBundleDraft|PK  BundleDraftId      FK  SellerId, ProductId, ComplementProductId, LocationId',1410,143,'#087a79')
 g.text((800,652),'Each arrow goes from one parent to many possible child records.',font=F(30),anchor='mm',fill='#142b4a')
 save('data-model')
if __name__=='__main__':draw(Path(__file__).parent)
