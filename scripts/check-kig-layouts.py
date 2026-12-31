# SPDX-License-Identifier: AGPL-3.0-or-later
# Mutations contain private input. Only write them to the isolated test directory.
from pypdf import PdfReader, PdfWriter
from pypdf.generic import DecodedStreamObject
from pathlib import Path
from decimal import Decimal
from datetime import datetime
import re, sys, xml.etree.ElementTree as ET

def verify(folder, inputs):
    for i, path in enumerate(inputs):
        src = PdfReader(path).pages[0]
        words = {}
        def visit(text, cm, tm, font, size):
            if text.strip():
                words[round(tm[4]),round(842-tm[5])] = text.strip()
        src.extract_text(visitor_text=visit)
        dy = -20 if i == 2 else 0
        pdf = PdfReader(folder / (path.stem + '-E.pdf'))
        xml = ET.fromstring(pdf.attachments['factur-x.xml'][0])
        def field(parent, name):
            return parent.findtext('.//{*}'+name)
        assert field(xml.find('.//{*}ExchangedDocument'),'ID') == words[174,323+dy]
        assert field(xml.find('.//{*}IssueDateTime'),'DateTimeString') == datetime.strptime(words[495,300+dy],'%d.%m.%Y').strftime('%Y%m%d')
        assert len(xml.findall('.//{*}IncludedSupplyChainTradeLineItem')) == 1
        buyer = xml.find('.//{*}BuyerTradeParty')
        assert field(buyer,'LineOne') == words[64,214+dy]
        if i == 2:
            assert field(buyer,'Name') == words[64,174]
        total = xml.find('.//{*}SpecifiedTradeSettlementHeaderMonetarySummation')
        for n,key in enumerate(['TaxBasisTotalAmount','TaxTotalAmount','GrandTotalAmount']):
            value, = [v for (x,y),v in words.items() if y==462+dy+n*15 and x>500]
            assert Decimal(field(total,key)) == Decimal(value.replace('.','').replace(',','.'))
        dates = xml.findall('.//{*}ActualDeliverySupplyChainEvent')
        assert len(dates)==int(i==0)
        if i==0:
            dt = datetime.strptime(words[104,431].split(':')[-1].strip(),'%d.%m.%Y')
            assert field(dates[0],'DateTimeString') == dt.strftime('%Y%m%d')
    invalid=folder / "invalid"
    invalid.mkdir()
    for i,replacement in enumerate([b'Leistungsdatum: 31.02.2027', b'Skonto: 3 %', b'Leistungsdatum: 01.01.2027; Leistungsdatum: 02.01.2027', b'10,00 EUR; Leistungsdatum: 01.01.2027']):
        page=PdfReader(inputs[0]).pages[0]
        data,n=re.subn(rb'Leistungsdatum: \d\d\.\d\d\.\d{4}',replacement,page.get_contents().get_data())
        assert n==1
        writer=PdfWriter()
        new=writer.add_page(page)
        stream=DecodedStreamObject()
        stream.set_data(data)
        new.replace_contents(stream)
        with (invalid / f'{i}.pdf').open('xb') as out:
            writer.write(out)

if __name__=='__main__':
    try:
        import tempfile
        folder = Path(sys.argv[1]).resolve()
        if folder.parent != Path(tempfile.gettempdir()).resolve() or not folder.name.startswith('bridge-layouts-'):
            sys.exit(1)
        verify(folder,list(map(Path,sys.argv[2:])))
    except Exception as exc:
        import traceback
        sys.exit(traceback.extract_tb(exc.__traceback__)[-1].lineno)
