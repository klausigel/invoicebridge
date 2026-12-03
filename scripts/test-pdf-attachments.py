"""Loopback regression for existing ZUGFeRD validation and payment import."""
import argparse
from importlib.util import module_from_spec, spec_from_file_location
from io import BytesIO
import json
import logging
from pathlib import Path

from pypdf import PdfReader, PdfWriter
from pypdf.generic import ArrayObject, NameObject, TextStringObject

SPEC = spec_from_file_location('fixture', Path(__file__).with_name('test-kig-invoice.py'))
KIG = module_from_spec(SPEC)
SPEC.loader.exec_module(KIG)
HTTP = KIG.HTTP


def variant(pdf, *, filename=None, index=None, second=None):
    writer = PdfWriter(BytesIO(pdf), incremental=True)
    root = writer.root_object
    names = root['/Names']['/EmbeddedFiles']['/Names']
    if index is not None:
        names[0] = TextStringObject(index)
    spec = names[1].get_object()
    if filename is not None:
        for key in ('/F', '/UF'):
            spec[NameObject(key)] = TextStringObject(filename)
    root[NameObject('/AF')] = ArrayObject([names[1]])
    if second is not None:
        writer.add_attachment('second.xml', second)
    output = BytesIO()
    writer.write(output)
    return output.getvalue()


def qualifying_original(folder):
    matches = []
    for path in folder.glob('*.pdf'):
        if path.stat().st_size != 207200:
            continue
        try:
            data = path.read_bytes()
            reader = PdfReader(BytesIO(data))
            names = reader.root_object['/Names']['/EmbeddedFiles']['/Names']
            spec = names[1].get_object()
            associated = reader.root_object['/AF']
            ef = spec['/EF']
            if (len(reader.pages) == 1 and len(names) == 2 and len(str(names[0])) == 14 and
                    not str(names[0]).lower().endswith('.xml') and len(associated) == 1 and names[1] == associated[0] and
                    spec['/F'] == spec['/UF'] == 'factur-x.xml' and spec['/AFRelationship'] == '/Alternative' and
                    ef.raw_get('/F') == ef.raw_get('/UF') and len(ef['/F'].get_data()) == 6922):
                matches.append(data)
        except Exception:
            continue
    return matches[0] if len(matches) == 1 else None


def run(args):
    profiles, _ = KIG.LOCAL.real_mode_fixtures()
    profile = profiles[0]
    profile['bank'] = KIG.dutch_account()
    source = KIG.fixture(profile['bank'])
    with KIG.LOCAL.local(args, profiles, 'local-real') as (port, _):
        key = profile['apiKey']

        def validate(pdf):
            response = HTTP.request(port, key, pdf, route='/v1/validate')
            assert response[0] in (200, 503), 'validation response'
            return json.loads(response[2])

        def payment(data, media='application/pdf'):
            return HTTP.request(port, key, data, media=media, route='/v1/payment/read')

        status, content_type, base = KIG.convert(port, profile, source, qr=False)
        assert (status, content_type) == (200, 'application/pdf'), 'synthetic baseline conversion'
        xml, = PdfReader(BytesIO(base)).attachments['factur-x.xml']
        direct_xml = payment(xml, media='application/xml')
        assert direct_xml[0] == 200 and json.loads(direct_xml[2])['source'] == 'xml'
        expected = json.loads(direct_xml[2])['fields']
        assert all(expected.values()), 'complete synthetic payment fields'
        for label, pdf in (('direct XML index', base),
                           ('non-XML index, shared Names and AF', variant(base, index='synthetic-key'))):
            formal = validate(pdf)
            assert formal['status'] == 'passed', (label, formal)
            assert len(formal['checks']) == 5 and all(c['state'] == 'passed' for c in formal['checks'])
            response = payment(pdf)
            assert response[0] == 200 and json.loads(response[2]) == {'source':'xml', 'fields':expected}, label
            print(f'PASS synthetic {label}: five formal checks and exact payment fields', flush=True)

        for label, pdf, code in (
            ('missing XML', source, 'unsupported_invoice'),
            ('distinct streams containing the same XML', variant(base, second=xml), 'payment_ambiguous'),
            ('FileSpec filename overrides XML index', variant(base, filename='attachment.bin'), 'unsupported_invoice'),
        ):
            result = validate(pdf)
            assert result['status'] != 'passed', label
            HTTP.problem(payment(pdf), code, 422)
            print(f'PASS synthetic {label}: no prefill and no validation success', flush=True)

        if args.original_dir:
            original = qualifying_original(args.original_dir)
            if original is None:
                print('Original: skipped, no unique metadata match', flush=True)
                return
            try:
                formal = validate(original)
                response = payment(original)
                parsed = json.loads(response[2])
                fields = parsed.get('fields', {})
                complete = response[0] == 200 and parsed.get('source') == 'xml' and all(
                    fields.get(name) for name in ('beneficiary', 'iban', 'bic', 'amount', 'reference'))
                print('Original formal:', [(c['name'], c['state']) for c in formal['checks']], flush=True)
                print(f'Original payment HTTP {response[0]}, all five fields present={bool(complete)}', flush=True)
            except Exception:
                print('Original: local verification interrupted', flush=True)
                raise SystemExit(1) from None
            assert complete, 'original payment fields'
    print('PASS temporary work directories removed', flush=True)


if __name__ == '__main__':
    logging.disable(logging.CRITICAL)
    parser = argparse.ArgumentParser()
    parser.add_argument('--publish', type=Path, required=True)
    parser.add_argument('--tools', type=Path, default=KIG.LOCAL.ROOT/'artifacts/Kig.InvoiceBridge-pre-checkin-clean-win-x64/tools')
    parser.add_argument('--original-dir', type=Path)
    run(parser.parse_args())
