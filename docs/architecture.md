# 架構與業務規則

## 系統分層
```mermaid
flowchart LR
  A[員工/資訊人員/管理員] --> B[HTML/CSS/JavaScript]
  B --> C[ASP.NET Core REST APIs]
  C --> D[認證、CSRF、權限與工單流程]
  D --> E[EF Core DeskDb]
  E --> F[(SQL Server)]
  E --> G[(SQLite 展示)]
```

```mermaid
erDiagram
  ACCOUNT ||--o{ TICKET : requests
  ACCOUNT o|--o{ TICKET : assigned
  ASSET ||--o{ TICKET : concerns
  TICKET ||--o{ TICKET_EVENT : contains
  ACCOUNT ||--o{ TICKET_EVENT : acts
```

## 工單流程
```mermaid
stateDiagram-v2
  [*] --> Open
  Open --> Assigned: 資訊人員指派
  Assigned --> InProgress: 負責人開始處理
  InProgress --> Resolved: 負責人記錄修復
  Resolved --> Closed: 申請人或管理員確認
  Resolved --> InProgress: 負責人記錄重開原因
```
管理員可代替負責人進行流程操作。結案不可直接重開；需建立新工單作為後續問題。
異動時更新 Guid revision（EF 標記並行權杖），資料庫更新條件包含原版本。
異動與履歷在同一次 SaveChanges 中提交；過期 revision 回傳 409。

| 權限 | 員工 | 工程師 | 管理員 |
|---|---|---|---|
| 查看工單 | 自己 | 全部 | 全部 |
| 報修設備 | 自己部門 | 全部 | 全部 |
| 指派 | 否 | 是 | 是 |
| 處理／解決／重開 | 否 | 自己負責 | 全部 |
| 確認結案 | 自己提出 | 自己提出 | 全部 |
| 登錄設備 | 否 | 否 | 是 |

## API
| 方法 | 路徑 | 說明 |
|---|---|---|
| GET | /api/csrf | 取得防偽權杖 |
| POST | /api/login、/api/logout | 登入／登出 |
| GET | /api/me | 會話資訊 |
| GET、POST | /api/assets | 設備清單、新增 |
| GET | /api/assets/{id} | 單一設備（同一權限範圍） |
| GET | /api/staff | 可指派資訊人員 |
| GET、POST | /api/tickets | 分頁搜尋、新增 |
| GET | /api/tickets/{id} | 明細及歷程 |
| POST | /api/tickets/{id}/transition | 狀態變更 |
| POST | /api/tickets/{id}/comments | 補充資料 |
| GET | /api/dashboard | 角色範圍內統計 |

伺服器執行角色與資料列權限，不能只靠前端隱藏按鈕。SQL Server／SQLite
查詢透過 EF Core 參數化查詢；輸出 HTML 使用 textContent 避免把留言當 HTML。
Cookie HttpOnly / SameSite Strict，非 Development 強制 Secure。
CSRF 驗證適用所有 API 異動；登入限流。密碼以 ASP.NET Core PasswordHasher 雜湊。
