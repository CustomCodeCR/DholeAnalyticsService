#!/usr/bin/env python3
"""Start the actual API twice against CI-only PostgreSQL/Redis and verify JWT scopes."""
import base64
import hashlib
import hmac
import json
import os
from pathlib import Path
import secrets
import subprocess
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen
import uuid

base = "http://127.0.0.1:18090"
secret = secrets.token_hex(32)
issuer = "AnalyticsCiIssuer"
audience = "AnalyticsCiAudience"
env = dict(os.environ, Postgres__ConnectionString="Host=127.0.0.1;Port=5432;Database=dhole_analytics_ci;Username=analytics_ci;Password=analytics_ci_only",
           Redis__ConnectionString="127.0.0.1:6379", Auth__Jwt__SecretKey=secret,
           Auth__Jwt__Issuer=issuer, Auth__Jwt__Audience=audience,
           Auth__Jwt__RequireHttpsMetadata="false", Kestrel__Endpoints__Http__Url=base,
           ASPNETCORE_ENVIRONMENT="Production")
expected = json.loads(Path("version.json").read_text())["version"]

def token(scope, subject=None):
    def enc(data):
        return base64.urlsafe_b64encode(data).rstrip(b"=").decode()
    header = enc(json.dumps({"alg":"HS256","typ":"JWT"}).encode())
    claims = enc(json.dumps({"iss":issuer,"aud":audience,"sub":subject or str(uuid.uuid4()),
        "jti":str(uuid.uuid4()),"exp":int(time.time())+120,"scope":scope}).encode())
    signing = header + "." + claims
    return signing + "." + enc(hmac.new(secret.encode(),signing.encode(),hashlib.sha256).digest())

def request(path, bearer=None, payload=None):
    headers = {"Authorization": "Bearer " + bearer} if bearer else {}
    if payload is not None:
        headers["Content-Type"] = "application/json"
    req = Request(base + path, headers=headers, data=json.dumps(payload).encode() if payload is not None else None)
    try:
        with urlopen(req, timeout=4) as response:
            return response.status, response.read()
    except HTTPError as error:
        return error.code, error.read()

def stop(process):
    if process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=15)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()

def start_api():
    return subprocess.Popen(["dotnet","Dhole.Analytics.Api.dll"], env=env,
        cwd="src/Dhole.Analytics.Api/bin/Release/net10.0")

workspace_owner = str(uuid.uuid4())
other_owner = str(uuid.uuid4())
dashboard_id = str(uuid.uuid4())
widget_id = str(uuid.uuid4())
for attempt in range(2):
    process = start_api()
    try:
        for _ in range(60):
            if process.poll() is not None:
                raise RuntimeError("Analytics API exited before readiness")
            try:
                code, body = request("/health")
                if code == 200:
                    assert json.loads(body)["version"] == expected
                    break
            except (URLError, TimeoutError):
                pass
            time.sleep(1)
        else:
            raise RuntimeError("Analytics API did not become ready")
        path = "/api/analytics/status"
        assert request(path)[0] == 401
        assert request(path,token("pricing.view"))[0] == 403
        assert request(path,token("analytics.dashboard.view"))[0] == 403
        assert request(path,token("dhole.analytics.workspace.view"))[0] == 403
        code, body = request(path, token("dhole.analytics.status.view"))
        assert code == 200 and json.loads(body)["datasetsEnabled"] is False
        print(f"PASS startup {attempt+1}: migrations, readiness, scopes 401/403/200")
        # Real CQRS + persisted catalog migration. Untrusted callers cannot self-publish.
        draft_path = "/api/analytics/catalog/drafts"
        query_token = token("dhole.analytics.datasets.view pricing.rate.view")
        admin_token = token("dhole.analytics.catalog-drafts.view dhole.analytics.catalog-drafts.view-detail dhole.analytics.catalog-drafts.create")
        assert request("/api/analytics/datasets", token("analytics.datasource.query pricing.rate.view"))[0] == 403
        assert request(draft_path, token("analytics.datasource.manage"))[0] == 403
        assert request("/api/analytics/metrics", query_token)[0] == 403
        assert request("/api/analytics/datasets/quotes/1", query_token)[0] == 403
        assert request(draft_path + "/1", token("dhole.analytics.catalog-drafts.view"))[0] == 403
        assert request(draft_path, token("dhole.analytics.catalog-drafts.view-detail"))[0] == 403
        assert request("/api/analytics/metrics", token("dhole.analytics.metrics.view pricing.rate.view"))[0] == 200
        assert request("/api/analytics/datasets")[0] == 401
        assert request("/api/analytics/datasets", token("analytics.dashboard.view"))[0] == 403
        assert request(draft_path, query_token)[0] == 403
        source = {"key":"pricing","ownerService":"DholePricingService","contractReference":"RateDto",
                  "contractVersion":"1.35.17","requiredScopes":["pricing.rate.view"],
                  "rowAccessPolicyKey":"pricing.effective-record-access","availability":0}
        field = {"key":"id","nameEs":"Cotización","nameEn":"Quote","description":"Stable identifier",
                 "dataType":1,"role":0,"nullable":False,"sensitivity":0,"requiredScopes":["pricing.rate.view"]}
        dataset = {"sourceKey":"pricing","key":"quotes","schemaVersion":1,"nameEs":"Cotizaciones",
                   "nameEn":"Quotes","description":"Draft only","grain":"One quote option","state":0,
                   "requiredScopes":["pricing.rate.view"],"fields":[field],"availability":0}
        draft = {"expectedRevision":0,"document":{"sources":[source],"datasets":[dataset],"relationships":[],"metrics":[]}}
        if attempt == 0:
            assert request(draft_path, query_token, draft)[0] == 403
            assert request(draft_path, token("analytics.datasource.manage"), draft)[0] == 403
            assert request(draft_path, token("dhole.analytics.catalog-drafts.view"), draft)[0] == 403
            source["availability"] = 2
            assert request(draft_path, admin_token, draft)[0] == 400
            source["availability"] = 0
            assert request(draft_path, admin_token, draft)[0] == 201
            assert request(draft_path, admin_token, draft)[0] == 409
        code, body = request(draft_path + "/1", token("dhole.analytics.catalog-drafts.view-detail"))
        assert code == 200 and json.loads(body)["revision"] == 1
        code, body = request(draft_path, token("dhole.analytics.catalog-drafts.view"))
        assert code == 200 and json.loads(body)["revision"] == 1
        code, body = request("/api/analytics/datasets", query_token)
        assert code == 200 and json.loads(body) == []
        print(f"PASS catalog restart {attempt+1}: protected drafts, persistence, conflict, unpublished data hidden")
        formula_path = "/api/analytics/preview/formula"
        payload = {"expression":"SAFE_DIVIDE(SUM(utility_usd),SUM(sale_usd))*100"}
        assert request(formula_path, payload=payload)[0] == 401
        assert request(formula_path, token("analytics.dashboard.view"), payload)[0] == 403
        assert request(formula_path, token("analytics.dashboard.view analytics.formula.create"), payload)[0] == 403
        assert request(formula_path, token("dhole.analytics.formulas.preview"), payload)[0] == 403
        formula_token = token("dhole.analytics.workspace.view dhole.analytics.formulas.preview")
        code, body = request(formula_path, formula_token, payload)
        assert code == 200 and float(json.loads(body)["value"]) == 25 and json.loads(body)["sampleData"] is True
        assert request(formula_path, formula_token, {"expression":"SUM(hidden_salary)"})[0] == 400
        print("PASS formula preview: real engine, synthetic rows, authorization, restricted fields")
        workspace_path = "/api/analytics/workspace"
        workspace_token = token("dhole.analytics.workspace.view dhole.analytics.workspace.save analytics.dashboard.create analytics.dashboard.edit analytics.dashboard.delete", workspace_owner)
        outsider = token("dhole.analytics.workspace.view", other_owner)
        readonly_owner = token("dhole.analytics.workspace.view", workspace_owner)
        assert request(workspace_path)[0] == 401
        assert request(workspace_path, token("pricing.view"))[0] == 403
        assert request(workspace_path, token("analytics.dashboard.view"))[0] == 403
        assert request(workspace_path, token("dhole.analytics.workspace.save"))[0] == 403
        doc = {"dashboards":[{"id":dashboard_id,"name":"Ventas","from":None,"to":None,"widgets":[
            {"id":widget_id,"metric":"pricing.sales.count","kind":"kpi","group":"none","size":"small","title":None}]}]}
        if attempt == 0:
            assert request(workspace_path, readonly_owner, {"expectedRevision":0,"document":doc})[0] == 403
            assert request(workspace_path, token("dhole.analytics.workspace.view analytics.dashboard.create", workspace_owner), {"expectedRevision":0,"document":doc})[0] == 403
            assert request(workspace_path, token("dhole.analytics.workspace.view dhole.analytics.workspace.save", workspace_owner), {"expectedRevision":0,"document":doc})[0] == 403
            code, body = request(workspace_path, workspace_token, {"expectedRevision":0,"document":doc})
            assert code == 200 and json.loads(body)["revision"] == 1
            assert request(workspace_path, workspace_token, {"expectedRevision":0,"document":doc})[0] == 409
            assert request(workspace_path, readonly_owner, {"expectedRevision":1,"document":{"dashboards":[]}})[0] == 403
        code, body = request(workspace_path, workspace_token)
        assert code == 200 and json.loads(body)["document"]["dashboards"][0]["id"] == dashboard_id
        code, body = request(workspace_path, outsider)
        assert code == 200 and json.loads(body)["document"]["dashboards"] == []
        print("PASS workspace: owner isolation, persistence, scope checks, concurrency")
        studio = "/api/analytics/studio"
        catalog_only = token("dhole.analytics.workspace.view dhole.analytics.studio.datasets.view pricing.rate-request.view-all")
        query_only = token("dhole.analytics.workspace.view dhole.analytics.studio.query.execute")
        assert request(studio+"/datasets")[0] == 401
        assert request(studio+"/datasets", token("analytics.dashboard.view analytics.datasource.query"))[0] == 403
        assert request(studio+"/datasets", query_only)[0] == 403
        assert request(studio+"/datasets", token("dhole.analytics.studio.datasets.view"))[0] == 403
        code, body = request(studio+"/datasets", catalog_only)
        assert code == 200 and isinstance(json.loads(body), list) and len(json.loads(body)) > 0
        invalid_query = {"dataset":"unknown","dimensions":[],"measures":[{"label":"Count","expression":"COUNT()"}]}
        assert request(studio+"/query", catalog_only, invalid_query)[0] == 403
        assert request(studio+"/query", query_only, invalid_query)[0] == 400
        assert request(studio+"/query", token("dhole.analytics.studio.query.execute"), invalid_query)[0] == 403
        print("PASS independent Studio metadata and query scopes")
        if attempt == 1:
            worker = subprocess.Popen(["dotnet","Dhole.Analytics.Workers.dll"], env=env,
                cwd="src/Dhole.Analytics.Workers/bin/Release/net10.0")
            try:
                time.sleep(12)
                assert worker.poll() is None, "Worker exited during startup"
                print("PASS worker startup")
            finally:
                stop(worker)
    finally:
        stop(process)

# The runtime-only deployment must not publish any business endpoint, even for a valid token.
env["Analytics__RuntimeOnly"] = "true"
process = start_api()
try:
    for _ in range(60):
        if process.poll() is not None:
            raise RuntimeError("Runtime-only API exited")
        try:
            code, body = request("/health")
            if code == 200:
                assert json.loads(body)["version"] == expected
                break
        except (URLError, TimeoutError):
            pass
        time.sleep(1)
    else:
        raise RuntimeError("Runtime-only API not ready")
    for path in ("/api/analytics/status", "/api/analytics/datasets", "/api/analytics/workspace"):
        assert request(path)[0] == 404
        assert request(path, token("dhole.analytics.workspace.view dhole.analytics.status.view dhole.analytics.studio.datasets.view dhole.analytics.studio.query.execute"))[0] == 404
    print("PASS runtime-only deployment: PostgreSQL/Redis healthy, business routes not mapped")
finally:
    stop(process)
