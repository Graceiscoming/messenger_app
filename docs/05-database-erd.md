# 05 – ER Diagram และ Database Schema (PostgreSQL)

```mermaid
erDiagram
    USERS ||--o{ REFRESH_TOKENS : has
    USERS ||--o{ FRIENDSHIPS : "requester"
    USERS ||--o{ FRIENDSHIPS : "addressee"
    USERS ||--o{ USER_BLOCKS : "blocker"
    USERS ||--o{ USER_BLOCKS : "blocked"
    USERS ||--o{ CONVERSATION_MEMBERS : joins
    CONVERSATIONS ||--|{ CONVERSATION_MEMBERS : has
    CONVERSATIONS ||--o{ MESSAGES : contains
    USERS ||--o{ MESSAGES : sends
    MESSAGES }o--o| ATTACHMENTS : has
    MESSAGES }o--o| STICKERS : uses
    MESSAGES }o--o| MESSAGES : "reply_to"
    MESSAGES ||--o{ MESSAGE_REACTIONS : has
    USERS ||--o{ MESSAGE_REACTIONS : reacts
    CONVERSATIONS }o--o| MESSAGES : "pinned_message"
    STICKER_PACKS ||--|{ STICKERS : contains
    USERS ||--o{ ATTACHMENTS : uploads
    USERS ||--o{ NOTES : posts
    USERS ||--o{ USER_NICKNAMES : "owner"
    USERS ||--o{ USER_NICKNAMES : "target"

    USERS {
        uuid id PK
        varchar username UK "lower-case unique"
        varchar display_name
        varchar password_hash
        varchar status_message
        varchar avatar_path
        timestamptz created_at
        timestamptz last_seen_at
        int failed_login_count
        timestamptz lockout_until
    }
    REFRESH_TOKENS {
        uuid id PK
        uuid user_id FK
        varchar token_hash UK
        timestamptz expires_at
        timestamptz revoked_at
    }
    FRIENDSHIPS {
        uuid id PK
        uuid requester_id FK
        uuid addressee_id FK
        smallint status "0=Pending 1=Accepted"
        timestamptz created_at
        timestamptz responded_at
    }
    USER_BLOCKS {
        uuid blocker_id PK,FK
        uuid blocked_id PK,FK
        timestamptz created_at
    }
    CONVERSATIONS {
        uuid id PK
        smallint type "0=Direct 1=Group"
        varchar name
        varchar avatar_path
        varchar direct_key UK "minId_maxId (Direct only)"
        uuid created_by_id FK
        timestamptz created_at
        bigint last_message_id
        timestamptz last_message_at
        bigint pinned_message_id FK "nullable, ON DELETE SET NULL"
        uuid pinned_by_id FK "nullable"
        timestamptz pinned_at
    }
    MESSAGE_REACTIONS {
        bigint message_id PK,FK
        uuid user_id PK,FK
        varchar emoji "max 16"
        timestamptz created_at
    }
    CONVERSATION_MEMBERS {
        uuid conversation_id PK,FK
        uuid user_id PK,FK
        smallint role "0=Member 1=Admin 2=Owner"
        timestamptz joined_at
        timestamptz left_at
        bigint last_read_message_id
    }
    MESSAGES {
        bigint id PK "identity"
        uuid conversation_id FK
        uuid sender_id FK
        smallint type "0=Text 1=Image 2=Sticker 3=System"
        varchar content
        uuid attachment_id FK
        int sticker_id FK
        bigint reply_to_message_id FK
        varchar note_reply_content "snapshot of the replied note, max 60"
        timestamptz created_at
        timestamptz unsent_at
    }
    NOTES {
        uuid id PK
        uuid user_id FK
        varchar content "1-60 chars"
        timestamptz created_at
        timestamptz expires_at "created_at + 24h"
    }
    USER_NICKNAMES {
        uuid owner_id PK,FK
        uuid target_id PK,FK
        varchar nickname "1-50 chars"
        timestamptz updated_at
    }
    ATTACHMENTS {
        uuid id PK
        uuid uploader_id FK
        varchar stored_file_name
        varchar original_file_name
        varchar content_type
        bigint size_bytes
        int width
        int height
        timestamptz uploaded_at
    }
    STICKER_PACKS {
        int id PK
        varchar name
        varchar thumbnail_path
    }
    STICKERS {
        int id PK
        int pack_id FK
        varchar code UK
        varchar image_path
    }
```

## Constraints และ Index

| ตาราง | Constraint / Index | วัตถุประสงค์ |
| :--- | :--- | :--- |
| users | `UNIQUE (lower(username))` | username ไม่ซ้ำ |
| friendships | `UNIQUE (LEAST(requester_id,addressee_id), GREATEST(requester_id,addressee_id))`; `CHECK (requester_id <> addressee_id)` | หนึ่งคู่ = หนึ่ง record |
| friendships | index `(addressee_id, status)` | ดึงคำขอที่รอตอบ |
| conversations | `UNIQUE (direct_key)` (nullable) | ห้อง 1:1 ไม่ซ้ำ |
| conversation_members | index `(user_id)` | ดึงห้องของผู้ใช้ |
| messages | index `(conversation_id, id DESC)` | cursor pagination ประวัติแชท |
| messages | `CHECK (type <> 0 OR content IS NOT NULL)` | ข้อความ text ต้องมีเนื้อหา |
| message_reactions | `PRIMARY KEY (message_id, user_id)`; FK ทั้งสอง `ON DELETE CASCADE` | 1 คน 1 reaction ต่อข้อความ (BR-12) |
| conversations | FK `pinned_message_id → messages ON DELETE SET NULL` | ห้องละ 1 ข้อความที่ปักหมุด (BR-13) |
| refresh_tokens | index `(user_id)`, `UNIQUE (token_hash)` | |
| notes | index `(user_id)`, index `(expires_at)`; FK `user_id ON DELETE CASCADE` | ดึงโน้ตที่ยังไม่หมดอายุของเพื่อน (BR-15) |
| user_nicknames | `PRIMARY KEY (owner_id, target_id)`; index `(target_id)`; FK ทั้งสอง `ON DELETE CASCADE` | 1 ชื่อเล่นต่อคู่ (BR-17) |

## Query ที่สำคัญ

```sql
-- ประวัติข้อความ (cursor)
SELECT * FROM messages
WHERE conversation_id = @cid AND (@before IS NULL OR id < @before)
ORDER BY id DESC LIMIT 30;

-- unread count ต่อห้อง
SELECT COUNT(*) FROM messages m
WHERE m.conversation_id = @cid AND m.id > COALESCE(@lastRead, 0)
  AND m.sender_id <> @me AND m.unsent_at IS NULL;
```

## Seed Data
- `sticker_packs` / `stickers`: seed อย่างน้อย 1 pack (8–16 รูป) ผ่าน `HasData()` ใน EF
