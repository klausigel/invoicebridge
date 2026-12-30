# SPDX-License-Identifier: AGPL-3.0-or-later
'''Offline reference check. Input: directory with official validator, unpacked
validator-configuration-xrechnung and xrechnung-testsuite; Java 21 executable.
Only the official standard instances and the synthetic negative control are used.
'''
from pathlib import Path
import hashlib
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

base = Path(sys.argv[1]).resolve()
java = Path(sys.argv[2]).resolve()
jar = base / "validator-1.6.3-standalone.jar"
config = base / "validator-configuration-xrechnung"
tests = base / "xrechnung-testsuite" / "instances" / "standard"
if hashlib.sha256(jar.read_bytes()).hexdigest() != "799e64befca97d4080e03608c80b85dd5a5ecc5f4ae4f35d1116ec2855b9a7c9":
    raise ValueError("Unexpected validator binary")
cases = sorted(tests.glob("*.xml"))
if len(cases) != 66 or not (config / "scenarios.xml").is_file():
    raise ValueError("Expected the XRechnung 3.0.2 configuration and standard suite dated 2026-08-31")


def validate(inputs, accept):
    with tempfile.TemporaryDirectory() as work:
        # KoSIT probes stdin even for file arguments. Provide an empty pipe on Windows.
        result = subprocess.run(
            [java, "-Xmx1g", "-XX:TieredStopAtLevel=1", "-jar", jar, "-s", config / "scenarios.xml",
             "-r", config, "-o", work, *inputs],
            cwd=work, input=b"", capture_output=True, timeout=240, check=False)
        if result.returncode != (0 if accept else 1):
            raise RuntimeError(f"Unexpected validator exit status {result.returncode} for {len(inputs)} documents")
        for path in inputs:
            report = ET.parse(Path(work) / (path.stem + "-report.xml"))
            if accept:
                if report.find(".//{*}accept") is None:
                    raise RuntimeError("Expected acceptance for " + path.name)
            elif report.find(".//{*}reject") is None or report.find(".//*[@code='BR-CO-16']") is None:
                raise RuntimeError("Expected BR-CO-16 rejection")


validate(cases, True)
print("PASS KoSIT 66/66 standard cases")
with tempfile.TemporaryDirectory() as tmp:
    # Change only the payable amount. Preserve the original namespace prefixes.
    import re
    from decimal import Decimal
    source = next(t for t in cases if t.name.endswith("_ubl.xml"))
    modified, count = re.subn(
        rb"(:PayableAmount\b[^>]*>)([0-9.]+)(</)",
        lambda m: m[1] + str(Decimal(m[2].decode()) + 1).encode() + m[3],
        source.read_bytes(), count=1)
    if count != 1:
        raise ValueError("Missing amount in reference case")
    negative = Path(tmp) / "negative.xml"
    negative.write_bytes(modified)
    validate([negative], False)
print("PASS KoSIT negative control BR-CO-16")
