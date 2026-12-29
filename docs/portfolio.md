# 面試與專案展示

## 五分鐘演示
1. 以 employee 登入，選擇行政部電腦，建立「無法上網」報修，補充已檢查網路線。
2. 登出，employee2 看不到該單，證明不是單純前端視覺隱藏。
3. tech 登入，指派給自己、開始處理、輸入修復說明並標記待確認。
4. employee 重新登入，確認結案；檢查完整操作紀錄。
5. admin 新增測試設備；展示重複編號拒絕、GitHub Actions 結果和 SQL Server 資料表。

## 建議練習
- 能自己從命令列啟動服務，理解 appsettings／環境變數。
- 讀 Models.cs：四個 Entity 如何關聯？Index 與 FK 的用途？
- 讀 Program.cs：如何檢查工單歸屬、角色、請求內容、並行版本？
- 讀 tests/smoke.py：為何未登入回 401，沒有角色回 403，別人的工單回 404，過期 revision 回 409？
- 讀 app.js：fetch 如何與 C# API 溝通；為何 textContent 而非 innerHTML？
- 用 SQL Server Management Studio 連上自己的測試資料庫，跑下面的唯讀查詢。

```sql
SELECT t.Id, t.Title, t.Status, a.Tag, r.DisplayName
FROM Tickets t
JOIN Assets a ON t.AssetId = a.Id
JOIN Accounts r ON t.RequesterId = r.Id
ORDER BY t.UpdatedUtc DESC;
SELECT Status, COUNT(*) AS TicketCount FROM Tickets GROUP BY Status;
SELECT TicketId, Action, CreatedUtc FROM TicketEvents ORDER BY TicketId, Id;
```

## 履歷摘要（在親自試用、學會後選用）
AI 協作開發企業 IT 設備報修管理系統，採用 ASP.NET Core、EF Core、
SQL Server，實作角色權限、工單狀態流程、歷程追蹤、並行控制及自動化驗收。
可展示本人參與的需求、驗收、面試操作與後續維護能力；勿聲稱獨立撰寫全部程式或已有企業上線經驗。
