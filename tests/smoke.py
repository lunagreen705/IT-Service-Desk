"""HTTP contract, real database persistence, authorization and workflow tests."""
import json, os, urllib.request, urllib.error, http.cookiejar
from pathlib import Path

BASE = os.environ.get("DESK_URL", "http://127.0.0.1:5080")
PASSWORD = os.environ["Demo__Password"]

class Client:
    def __init__(self):
        self.http = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.token = None
    def call(self, path, code=200, method="GET", data=None, csrf=True):
        headers = {}
        if csrf and method != "GET":
            if self.token is None: self.refresh()
            headers["X-CSRF-TOKEN"] = self.token
        if data is not None: headers["Content-Type"] = "application/json"
        req = urllib.request.Request(BASE + path, data=None if data is None else json.dumps(data).encode(), headers=headers, method=method)
        try:
            response = self.http.open(req, timeout=20)
        except urllib.error.HTTPError as e:
            response = e
        raw = response.read()
        assert response.code == code, (path, response.code, code, raw[:700])
        if raw and response.headers.get("Content-Type", "").startswith("application/json"):
            return json.loads(raw)
        return raw
    def refresh(self):
        self.token = self.call("/api/csrf")["token"]
    def login(self, username):
        account = self.call("/api/login", method="POST", data={"username": username, "password": PASSWORD})
        self.refresh()
        assert self.call("/api/me")["id"] == account["id"]
        return account

guest = Client()
assert guest.call("/health")["status"] == "ok"
assert b"IT Service Desk" in guest.call("/")
guest.call("/api/tickets", 401)
guest.call("/api/login", 400, "POST", {"username":"employee","password":PASSWORD}, csrf=False)
guest.call("/api/login", 401, "POST", {"username":"employee","password":"wrong-password"})
employee, other, tech, admin = [Client() for _ in range(4)]
e, o, t, a = [c.login(n) for c,n in zip([employee,other,tech,admin],["employee","employee2","tech","admin"])]
mine = employee.call("/api/assets")
theirs = other.call("/api/assets")
assert mine and theirs and all(x["department"] == e["department"] for x in mine)
assert len(tech.call("/api/assets")) >= 4
assert employee.call("/api/assets/"+str(mine[0]["id"]))["tag"] == mine[0]["tag"]
employee.call("/api/assets/"+str(theirs[0]["id"]),404)
assert employee.call("/api/staff",403) == b""
employee.call("/api/assets",403,"POST",{"tag":"BAD","name":"Bad","department":"行政部","category":"電腦"})
admin.call("/api/assets",201,"POST",{"tag":"CI-009","name":"測試電腦","department":e["department"],"category":"電腦"})
admin.call("/api/assets",409,"POST",{"tag":"ci-009","name":"重複","department":e["department"],"category":"電腦"})
employee.call("/api/tickets",404,"POST",{"title":"Unauthorized asset","description":"test","assetId":theirs[0]["id"],"priority":"Normal"})
employee.call("/api/tickets",400,"POST",{"title":"", "description":"test","assetId":mine[0]["id"],"priority":"Normal"})
ticket = employee.call("/api/tickets",201,"POST",{"title":"QA 連線測試","description":"網路介面測試 <script>","assetId":mine[0]["id"],"priority":"Critical"})
id = ticket["id"]
path = f"/api/tickets/{id}"
assert employee.call(path)["status"] == "Open"
assert other.call("/api/tickets")["total"] == 0
other.call(path,404)
other.call(path+"/comments",404,"POST",{"revision":ticket["revision"],"text":"Forbidden"})
employee.call(path+"/comments",400,"POST",{"revision":ticket["revision"],"text":"No CSRF"}, csrf=False)
employee.call(path+"/transition",400,"POST",{"revision":ticket["revision"],"status":"Assigned","assigneeId":t["id"]})
assert employee.call("/api/tickets?q=QA")["total"] == 1
assert employee.call("/api/tickets?status=Open&q=QA")["total"] == 1
assert employee.call("/api/tickets?status=Closed&q=QA")["total"] == 0
assert employee.call("/api/dashboard")["urgent"] == 1
rev = employee.call(path+"/comments",200,"POST",{"revision":ticket["revision"],"text":"補充網路線測試"})["revision"]
tech.call(path+"/transition",409,"POST",{"revision":ticket["revision"],"status":"Assigned","assigneeId":t["id"]})
tech.call(path+"/transition",400,"POST",{"revision":rev,"status":"Resolved","note":"skip"})
tech.call(path+"/transition",400,"POST",{"revision":rev,"status":"Assigned","assigneeId":e["id"]})
rev = tech.call(path+"/transition",200,"POST",{"revision":rev,"status":"Assigned","assigneeId":t["id"]})["revision"]
rev = tech.call(path+"/transition",200,"POST",{"revision":rev,"status":"InProgress"})["revision"]
tech.call(path+"/transition",400,"POST",{"revision":rev,"status":"Resolved","note":""})
rev = tech.call(path+"/transition",200,"POST",{"revision":rev,"status":"Resolved","note":"更換網路線，通過連線驗證。"})["revision"]
tech.call(path+"/transition",400,"POST",{"revision":rev,"status":"Closed"})
rev = employee.call(path+"/transition",200,"POST",{"revision":rev,"status":"Closed"})["revision"]
detail = employee.call(path)
assert detail["status"] == "Closed" and detail["assigneeId"] == t["id"]
assert employee.call("/api/tickets?status=Closed&q=QA")["total"] == 1
assert len(detail["events"]) == 6, detail["events"]
assert detail["description"] == "網路介面測試 <script>"
assert employee.call("/api/dashboard")["urgent"] == 0
employee.call(path+"/comments",400,"POST",{"revision":rev,"text":"Already closed"})
employee.call("/api/logout",204,"POST")
employee.call(path,401)
assert "passwordHash" not in json.dumps(detail)
print("DESK_SMOKE_OK: auth, CSRF, department isolation, validation, duplicate assets, stale versions, workflow, audit, dashboard, logout")
