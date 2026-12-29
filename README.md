# IT Service Desk｜企業 IT 設備報修管理系統

**版本 0.1.0｜求職展示 MVP**

求職作品：以中小企業行政、財務與資訊部門的設備報修流程為例，實作
員工回報、資訊人員處理、管理員維護設備、工單歷史及即時統計。
示範資料為虛構；不是已於真實企業使用的正式產品。

## 功能
- 角色分工：員工只能查看自己工單及部門設備；資訊人員管理所有工單，管理員新增設備。
- 工單：新增、篩選、分頁、指派、處理、解決、重開、確認結案。
- 設備清冊：獨立設備編號及部門、類別；工單關聯設備。
- 處理履歷：記錄建立、留言、狀態、操作者與時間。
- 主管／員工各自統計；依登入角色決定可讀取的範圍。
- 防偽驗證、雜湊密碼、Cookie 身分驗證、角色限制、資料庫並行版本控制。

## 技術
C# / ASP.NET Core 10 / EF Core 10 / SQL Server 2022 / SQLite（本機展示）/
JavaScript、HTML、CSS / GitHub Actions。
後端 API 是實際 C# 程式及資料庫，不是只有畫面模擬。
使用 .NET 10 LTS。EF Core SQL Server 說明：[Microsoft Learn](https://learn.microsoft.com/ef/core/providers/sql-server/)。

## 本機展示（Windows PowerShell）
安裝 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，開啟 PowerShell，
進入專案根目錄：
```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://127.0.0.1:5080"
$env:Demo__Initialize = "true"
$env:Demo__Password = Read-Host "請設定至少12字元的本機示範密碼"
dotnet run --project src/ServiceDesk
```
開啟 http://127.0.0.1:5080 。首次建立專用 SQLite 資料庫，帳號
`employee`、`employee2`、`tech`、`admin` 使用你剛設定的同一示範密碼。
密碼不是公開的，第一次建立後不會因更改環境變數而自動變更。
僅限自己的電腦離線演示，不可將共用示範帳密公開部署。

macOS／Linux：
```bash
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS=http://127.0.0.1:5080
export Demo__Initialize=true
read -s -p "Demo password: " Demo__Password; export Demo__Password
dotnet run --project src/ServiceDesk
```

### SQL Server 模式
準備授權允許開發用途的 SQL Server 2022 或更新版本，專門建立新的測試資料庫；
請勿連接公司既有資料庫。將環境變數設定為：
- `Database__Provider=SqlServer`
- `ConnectionStrings__Desk`：你自己的 SQL Server 連線字串，含專用資料庫名稱與安全認證。
- 其他示範設定同上。正式資料庫應使用 TLS 憑證及最小權限登入；測試環境才使用 `TrustServerCertificate=True`。
首次啟用示範初始化會由 EF Core EnsureCreated 建立 schema 與範例紀錄。
這是新建示範資料庫流程，未使用正式環境 migration；不能拿來升級已存在的資料庫。

## 驗收
```bash
dotnet build src/ServiceDesk -c Release
# 請讓服務在 localhost:5080 執行，並使用全新示範資料庫：
python tests/smoke.py
python -m pip install playwright==1.57.0
python -m playwright install chromium
python tests/browser.py
```
GitHub Actions 分成 SQLite + 真實 Chromium、SQL Server 容器兩個驗收工作。
驗收腳本會建立新工單和設備，需使用新測試資料庫，不可對正式資料執行。
查看實際結果：[CI](https://github.com/lunagreen705/IT-Service-Desk/actions)。最新成功的 SQLite 工作亦提供 `desk-ui-screenshots` 下載檔，包含實際工作台、處理歷程與手機版畫面。

## 工程設計
- [架構、資料模型與權限](docs/architecture.md)
- [面試操作劇本與學習指南](docs/portfolio.md)
- [驗收範圍與已知限制](docs/acceptance.md)

## 資料與程式來源
虛構示範資料，AI 協助開發。本專案用於學習、驗收與技術展示；
求職面試時請誠實說明 AI 參與範圍，親自執行並熟悉程式。
未設定對外開放授權；倉庫先以私人方式交付。
