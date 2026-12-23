# SPDX-License-Identifier: AGPL-3.0-or-later
"""Original document and transfer arrow, rasterized separately for each Windows size."""
import io, struct
from pathlib import Path
from PIL import Image, ImageDraw
root=Path(__file__).resolve().parents[1]
def draw(size):
    scale=8
    n=size*scale
    def coords(*v):return [round(x*n/64) for x in v]
    mask=Image.new('L',(n,n))
    ImageDraw.Draw(mask).rounded_rectangle((0,0,n-1,n-1),radius=n*0.215,fill=255)
    im=Image.new('RGBA',(n,n))
    d=ImageDraw.Draw(im)
    for y in range(n):
        t=y/n
        d.line((0,y,n,y),fill=(int(13-8*t),int(136-65*t),int(139-53*t)))
    im.putalpha(mask)
    d.polygon(coords(14,9,35,9,46,20,46,54,14,54),fill='#f5fffe')
    d.polygon(coords(34,9,46,21,34,21),fill='#73d5cc')
    d.rounded_rectangle(coords(20,19,30,22),n*.02,fill='#197b80')
    if size>=24:d.rounded_rectangle(coords(20,26,38,29),n*.02,fill='#197b80')
    d.polygon(coords(20,35,37,35,37,28,55,41,37,55,37,47,20,47),fill='#084a53')
    d.polygon(coords(24,38,40,38,40,34,50,41,40,49,40,44,24,44),fill='#72f8d3')
    return im.resize((size,size),Image.Resampling.LANCZOS)
sizes=(16,20,24,32,40,48,64,96,128,256)
header=struct.pack('<HHH',0,1,len(sizes))
data=b''
for size in sizes:
    buf=io.BytesIO()
    draw(size).save(buf,'PNG')
    header+=struct.pack('<BBBBHHII',size%256,size%256,0,0,1,32,buf.tell(),6+16*len(sizes)+len(data))
    data+=buf.getvalue()
(root/'desktop/wwwroot/InvoiceBridge.ico').write_bytes(header+data)
draw(64).save(root/'desktop/wwwroot/InvoiceBridge.png')
