#!/usr/bin/env python3
"""Foundation staging acceptance; dedicated Auth QA accounts, no business writes."""
import json
import os
from pathlib import Path
import subprocess
from datetime import datetime, timezone
from urllib.request import Request, build_opener, ProxyHandler, HTTPRedirectHandler
from urllib.error import HTTPError, URLError

ORIGIN = "http://127.0.0.1:18080"
SCOPE = "analytics.dashboard.view"
class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None
opener = build_opener(ProxyHandler({}), NoRedirect())
report = {"environment":"staging","expectedVersion":"0.1.3",
          "observedAtUtc":datetime.now(timezone.utc).isoformat(),"authenticated":False,
          "productionModified":False,"statusCodes":{},"problems":[]}

def request(path, bearer=None, payload=None):
    headers = {"Accept":"application/json","Cache-Control":"no-store"}
    if bearer: headers["Authorization"] = "Bearer " + bearer
    if payload is not None: headers["Content-Type"] = "application/json"
    req = Request(ORIGIN + path, headers=headers, data=json.dumps(payload).encode() if payload is not None else None)
    try:
        with opener.open(req, timeout=12) as response:
            return response.status, response.read(32768)
    except HTTPError as error:
        return error.code, b""

def login(email, password, label):
    code, body = request("/api/auth/login", payload={"email":email,"password":password})
    report["statusCodes"][label+"Login"] = code
    if code != 200:
        raise RuntimeError(label+" QA login did not return HTTP 200")
    data = json.loads(body)
    if data.get("mustChangePassword") or not data.get("accessToken"):
        raise RuntimeError(label+" QA account not ready")
    return data["accessToken"]

def run():
    # Never contact an unverified loopback port or any production host.
    result = subprocess.run(["docker","ps","--filter","label=com.docker.compose.project=dhole-staging",
        "--filter","label=com.docker.compose.service=api-gateway","--format","{{.Ports}}"],
        capture_output=True,text=True,check=True,timeout=15)
    ports = result.stdout.strip().splitlines()
    if len(ports) != 1 or "127.0.0.1:18080->8080/tcp" not in ports[0]:
        raise RuntimeError("Could not prove staging Gateway loopback binding")
    report["stagingTopologyVerified"] = True
    path = "/api/analytics/status"
    code,_ = request(path)
    report["statusCodes"]["anonymous"] = code
    if code != 401:
        raise RuntimeError("Anonymous Gateway request must be 401")
    names = ["ANALYTICS_STAGING_ALLOWED_EMAIL","ANALYTICS_STAGING_ALLOWED_PASSWORD",
             "ANALYTICS_STAGING_DENIED_EMAIL","ANALYTICS_STAGING_DENIED_PASSWORD"]
    values = [os.environ.get(name,"") for name in names]
    if not all(values):
        raise RuntimeError("Dedicated staging QA credentials are not configured")
    if values[0].casefold() == values[2].casefold():
        raise RuntimeError("Distinct authorized and unauthorized QA accounts required")
    allowed = login(values[0],values[1],"allowed")
    denied = login(values[2],values[3],"denied")
    if allowed == denied:
        raise RuntimeError("Distinct Auth sessions required")
    code,_ = request(path, denied)
    report["statusCodes"]["denied"] = code
    if code != 403:
        raise RuntimeError("Authenticated account without Analytics scope must be 403")
    code,body = request(path, allowed)
    report["statusCodes"]["allowed"] = code
    if code != 200:
        raise RuntimeError("Authorized account must be 200")
    response = json.loads(body)
    if response.get("service") != "DholeAnalyticsService" or response.get("version") != report["expectedVersion"] or response.get("datasetsEnabled") is not False:
        raise RuntimeError("Unexpected foundation response or version")
    report["authenticated"] = True

try:
    run()
except RuntimeError as error:
    report["problems"].append(str(error))
except (OSError, URLError, TimeoutError, ValueError, KeyError) as error:
    report["problems"].append("Probe failed: "+type(error).__name__)
finally:
    path = Path("AnalyticsAcceptance/staging-gateway.json")
    path.parent.mkdir(parents=True,exist_ok=True)
    path.write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print(json.dumps(report))
raise SystemExit(0 if report["authenticated"] else 1)
