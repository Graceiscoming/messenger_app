# คู่มือไล่โค้ดของแต่ละคน (เผื่ออาจารย์ให้เปิดไฟล์)

| ผู้พูด | หน้า (ลำดับใหม่ใน Canva) |
|---|---|
| เกรซ | 1–7 (เปิด, ภาพรวม, Use case diagram + text) |
| นาย | 8 (3 Layer), 20 (การทดสอบ), 21 (การใช้ AI) |
| เซน | 9 (C4), 10–11 (Data Dictionary) |
| หรั่ง | 12 (State Diagram), 13 (Screen Flow) |
| ฟลุ๊ก | 14–15 (ER Diagram), 16–18 (REST API), 19 (Business Rules & Security) |

เลขหลัง `:` คือบรรทัดที่เริ่มเมธอด กดลิงก์แล้วไปบรรทัดนั้นได้เลย
หลักจำง่าย: business rule เกือบทั้งหมดอยู่ใน `src/Messenger.Domain/Services/` ส่วน controller แค่รับ request แล้วส่งต่อ ถ้าโดนถามว่า "กฎนี้อยู่ตรงไหน" ให้เปิด service ก่อน

---

## เกรซ: หน้า 1–7

**หน้า 1–2 ภาพรวม**
| เรื่อง | ไฟล์ |
|---|---|
| รันทั้งระบบคำสั่งเดียว | [docker-compose.yml](../../docker-compose.yml), [readme.md](../../readme.md) |
| 3 layer = 3 project | [Messenger.sln](../../Messenger.sln) (`src/Messenger.Api`, `Messenger.Domain`, `Messenger.Data`) + `web/` |
| ฟีเจอร์ทั้งหมด / ข้อกำหนด | [docs/01-requirements.md](../01-requirements.md) |
| 46 endpoints | [Controllers/](../../src/Messenger.Api/Controllers) |
| 11 realtime events | [SignalRNotifier.cs](../../src/Messenger.Api/Hubs/SignalRNotifier.cs) |

**หน้า 3–7 Use case**
| Use case | ไฟล์ |
|---|---|
| UC-01/02 สมัคร / ล็อกอิน / refresh / logout | [AuthService.cs:26](../../src/Messenger.Domain/Services/AuthService.cs#L26), [:44](../../src/Messenger.Domain/Services/AuthService.cs#L44), [:71](../../src/Messenger.Domain/Services/AuthService.cs#L71), [:91](../../src/Messenger.Domain/Services/AuthService.cs#L91) |
| UC-03 ค้นหาผู้ใช้ (ไม่รวมตัวเองและคนที่บล็อกเรา) | [UserService.cs:58](../../src/Messenger.Domain/Services/UserService.cs#L58) `SearchAsync` |
| UC-03 ส่งคำขอ (400 / 403 / 409 / ยอมรับอัตโนมัติ) | [FriendService.cs:34](../../src/Messenger.Domain/Services/FriendService.cs#L34) |
| UC-04 ยอมรับ / ปฏิเสธ / ยกเลิก | [FriendService.cs:67](../../src/Messenger.Domain/Services/FriendService.cs#L67), [:82](../../src/Messenger.Domain/Services/FriendService.cs#L82), [:96](../../src/Messenger.Domain/Services/FriendService.cs#L96) |
| UC-06 ส่งข้อความ (สิทธิ์, 1–2000, transaction, broadcast) | [MessageService.cs:44](../../src/Messenger.Domain/Services/MessageService.cs#L44) `SendCoreAsync` |
| UC-06 อัปโหลดรูป (ตรวจชนิดจากเนื้อไฟล์, 5 MB → 413) | [FileStorageService.cs:25](../../src/Messenger.Domain/Services/FileStorageService.cs#L25), [ImageInspector.cs:14](../../src/Messenger.Api/Infrastructure/ImageInspector.cs#L14) |
| UC-07 รายการห้อง + unread / ประวัติทีละ 30 / อ่านแล้ว | [ConversationService.cs:28](../../src/Messenger.Domain/Services/ConversationService.cs#L28), [MessageService.cs:113](../../src/Messenger.Domain/Services/MessageService.cs#L113), [ConversationService.cs:235](../../src/Messenger.Domain/Services/ConversationService.cs#L235) |
| UC-08 Unsend (403 / 409) | [MessageService.cs:128](../../src/Messenger.Domain/Services/MessageService.cs#L128) |
| UC-09 สร้างกลุ่ม / เพิ่ม / ลบ / ออก (โอน Owner) / ตั้ง role | [ConversationService.cs:66](../../src/Messenger.Domain/Services/ConversationService.cs#L66), [:121](../../src/Messenger.Domain/Services/ConversationService.cs#L121), [:144](../../src/Messenger.Domain/Services/ConversationService.cs#L144), [:167](../../src/Messenger.Domain/Services/ConversationService.cs#L167), [:198](../../src/Messenger.Domain/Services/ConversationService.cs#L198) |
| exception ที่กลายเป็น 400/403/404/409 | [Exceptions.cs](../../src/Messenger.Domain/Exceptions/Exceptions.cs) |
| ข้อความ use case ฉบับเต็ม / diagram | [docs/01-requirements.md](../01-requirements.md), [docs/02-use-case-diagram.md](../02-use-case-diagram.md) |

---

## นาย: หน้า 8, 20, 21

**หน้า 8 สถาปัตยกรรม 3 Layer**
| เรื่อง | ไฟล์ |
|---|---|
| Domain ไม่อ้างอิงใคร / Data อ้างอิง Domain / Api อ้างอิงทั้งคู่ | [Messenger.Domain.csproj](../../src/Messenger.Domain/Messenger.Domain.csproj), [Messenger.Data.csproj](../../src/Messenger.Data/Messenger.Data.csproj), [Messenger.Api.csproj](../../src/Messenger.Api/Messenger.Api.csproj) |
| Domain ประกาศ interface (Dependency Inversion) | [Abstractions/Repositories.cs](../../src/Messenger.Domain/Abstractions/Repositories.cs) (`IUserRepository` ฯลฯ), [Abstractions/Infrastructure.cs:58](../../src/Messenger.Domain/Abstractions/Infrastructure.cs#L58) (`IRealtimeNotifier`) |
| Data implement repository | [Repositories.cs:16](../../src/Messenger.Data/Repositories/Repositories.cs#L16) |
| Api implement notifier / token / file store | [SignalRNotifier.cs](../../src/Messenger.Api/Hubs/SignalRNotifier.cs), [JwtTokenService.cs](../../src/Messenger.Api/Infrastructure/JwtTokenService.cs), [LocalFileStore.cs](../../src/Messenger.Api/Infrastructure/LocalFileStore.cs) |
| ต่อทุก layer เข้าด้วยกัน | [Program.cs:49](../../src/Messenger.Api/Program.cs#L49) (`AddDomain`, `AddData`), [Domain/DependencyInjection.cs:13](../../src/Messenger.Domain/DependencyInjection.cs#L13), [Data/DependencyInjection.cs:11](../../src/Messenger.Data/DependencyInjection.cs#L11) |
| controller ไม่มี logic (ตัวอย่าง) | [FriendsController.cs](../../src/Messenger.Api/Controllers/FriendsController.cs) |
| ฝั่ง Presentation: React Query + SignalR อัปเดต cache | [hooks/queries.ts](../../web/src/hooks/queries.ts), [hubs/useRealtime.ts](../../web/src/hubs/useRealtime.ts) |

**หน้า 20 การทดสอบและการสาธิต**
| เรื่อง | ไฟล์ |
|---|---|
| Unit test 192 ตัว (xUnit + NSubstitute) | [tests/Messenger.Domain.Tests/](../../tests/Messenger.Domain.Tests), เช่น [FriendServiceTests.cs](../../tests/Messenger.Domain.Tests/FriendServiceTests.cs), [MessageServiceTests.cs](../../tests/Messenger.Domain.Tests/MessageServiceTests.cs), [ConversationServiceTests.cs](../../tests/Messenger.Domain.Tests/ConversationServiceTests.cs) |
| repository ในหน่วยความจำที่ unit test ใช้ | [TestKit/InMemoryStore.cs](../../tests/Messenger.Domain.Tests/TestKit/InMemoryStore.cs), [TestKit/World.cs](../../tests/Messenger.Domain.Tests/TestKit/World.cs) |
| Integration test 39 ตัว | [ApiTests.cs](../../tests/Messenger.Api.Tests/ApiTests.cs), [ReactionSearchPinApiTests.cs](../../tests/Messenger.Api.Tests/ReactionSearchPinApiTests.cs), [NoteTests.cs](../../tests/Messenger.Api.Tests/NoteTests.cs), [NicknameTests.cs](../../tests/Messenger.Api.Tests/NicknameTests.cs) |
| WebApplicationFactory + PostgreSQL จริงใน container | [ApiFixture.cs:19](../../tests/Messenger.Api.Tests/ApiFixture.cs#L19), [:41](../../tests/Messenger.Api.Tests/ApiFixture.cs#L41) |
| ไฟล์ .http 55 requests | [Messenger.Api.http](../../src/Messenger.Api/Messenger.Api.http) |

คำสั่งที่ควรลองรันล่วงหน้า:
```
dotnet test tests/Messenger.Domain.Tests
dotnet test tests/Messenger.Api.Tests   # ต้องเปิด Docker ไว้ (Testcontainers)
docker compose up
```

**หน้า 21 การใช้ AI**
| เรื่อง | ไฟล์ |
|---|---|
| บันทึกทุกงานที่ใช้ AI | [docs/ai-usage-log.md](../ai-usage-log.md) |
| ทุกครั้งที่โค้ดต่างจากแบบ | [docs/decisions.md](../decisions.md) |
| กติกาที่บังคับ AI (เอกสารเป็นข้อบังคับ, ห้ามแก้ข้าม layer) | [CLAUDE.md](../../CLAUDE.md) |
| agent แยกตาม layer | [.claude/agents/](../../.claude/agents), [docs/09-agent-team.md](../09-agent-team.md) |

---

## เซน: หน้า 9–11

**หน้า 9 C4 Container**
| กล่อง / เส้นบนสไลด์ | ไฟล์ |
|---|---|
| ทุก container (db, api, web, pgadmin) + volume | [docker-compose.yml](../../docker-compose.yml) |
| nginx: เสิร์ฟ SPA + proxy /api, /hubs → api:8080 | [nginx.conf:43](../../web/nginx.conf#L43), [:55](../../web/nginx.conf#L55) |
| image ของ web / api | [web/Dockerfile](../../web/Dockerfile), [src/Dockerfile](../../src/Dockerfile) |
| Messenger API (composition root) | [Program.cs](../../src/Messenger.Api/Program.cs) |
| File Storage (Docker volume) | [LocalFileStore.cs](../../src/Messenger.Api/Infrastructure/LocalFileStore.cs) |
| ค่าตั้งต้น (token, 5 MB, 24 ชม.) | [appsettings.json](../../src/Messenger.Api/appsettings.json) |
| เอกสาร C4 | [docs/03-architecture-c4.md](../03-architecture-c4.md) |

**หน้า 10–11 Data Dictionary**
| ฟิลด์บนสไลด์ | ไฟล์ |
|---|---|
| username / normalized / display_name | [User.cs:26](../../src/Messenger.Domain/Entities/User.cs#L26) |
| failed_login_count / lockout (ล็อกแล้วรีเซ็ตเป็น 0) | [User.cs:39](../../src/Messenger.Domain/Entities/User.cs#L39) `RegisterFailedLogin` |
| password_hash (PBKDF2) | [PasswordHasherAdapter.cs](../../src/Messenger.Api/Infrastructure/PasswordHasherAdapter.cs) |
| token_hash (SHA-256) / revoked_at | [JwtTokenService.cs:46](../../src/Messenger.Api/Infrastructure/JwtTokenService.cs#L46), [RefreshToken.cs](../../src/Messenger.Domain/Entities/RefreshToken.cs) |
| friendships / user_blocks / user_nicknames / notes | [Friendship.cs](../../src/Messenger.Domain/Entities/Friendship.cs), [UserBlock.cs](../../src/Messenger.Domain/Entities/UserBlock.cs), [UserNickname.cs](../../src/Messenger.Domain/Entities/UserNickname.cs), [Note.cs](../../src/Messenger.Domain/Entities/Note.cs) |
| direct_key, last_message, pinned | [Conversation.cs:41](../../src/Messenger.Domain/Entities/Conversation.cs#L41) `CreateDirect`, [:100](../../src/Messenger.Domain/Entities/Conversation.cs#L100) `Pin`, [:117](../../src/Messenger.Domain/Entities/Conversation.cs#L117) `RegisterMessage` |
| role / left_at / last_read_message_id | [ConversationMember.cs](../../src/Messenger.Domain/Entities/ConversationMember.cs) |
| type 0–3, content, unsent_at, note_reply_content | [Message.cs](../../src/Messenger.Domain/Entities/Message.cs) |
| emoji 6 ตัว | [MessageReaction.cs](../../src/Messenger.Domain/Entities/MessageReaction.cs) |
| stored_file_name (สุ่ม) | [Misc.cs:17](../../src/Messenger.Domain/Entities/Misc.cs#L17) |
| ค่า enum ทั้งหมด | [Enums.cs](../../src/Messenger.Domain/Enums/Enums.cs) |
| ความยาว varchar / NOT NULL | [EntityConfigurations.cs](../../src/Messenger.Data/Configurations/EntityConfigurations.cs) |

---

## หรั่ง: หน้า 12–13

**หน้า 12 State Diagram: ความสัมพันธ์เพื่อน**
| Transition บนสไลด์ | ไฟล์ |
|---|---|
| สถานะ Pending / Accepted (ค่า 0, 1) | [Enums.cs](../../src/Messenger.Domain/Enums/Enums.cs) |
| ส่งคำขอ → Pending (ถ้าอีกฝ่ายขอมาก่อน = ยอมรับอัตโนมัติ) | [FriendService.cs:34](../../src/Messenger.Domain/Services/FriendService.cs#L34), [Friendship.cs:21](../../src/Messenger.Domain/Entities/Friendship.cs#L21) |
| ยอมรับ → Accepted | [FriendService.cs:67](../../src/Messenger.Domain/Services/FriendService.cs#L67), [Friendship.cs:32](../../src/Messenger.Domain/Entities/Friendship.cs#L32) |
| ปฏิเสธ / ยกเลิก → ลบ record | [FriendService.cs:82](../../src/Messenger.Domain/Services/FriendService.cs#L82), [:96](../../src/Messenger.Domain/Services/FriendService.cs#L96) |
| ลบเพื่อน → ห้อง 1:1 read-only | [FriendService.cs:111](../../src/Messenger.Domain/Services/FriendService.cs#L111) |
| บล็อก (ตัดเพื่อน/ลบคำขอที่ค้าง) / เลิกบล็อก | [UserService.cs:70](../../src/Messenger.Domain/Services/UserService.cs#L70), [:97](../../src/Messenger.Domain/Services/UserService.cs#L97) |

**หน้า 12 State Diagram: ข้อความและโน้ต**
| Transition | ไฟล์ |
|---|---|
| Sent → Read | [ConversationService.cs:235](../../src/Messenger.Domain/Services/ConversationService.cs#L235), [ConversationMember.cs:41](../../src/Messenger.Domain/Entities/ConversationMember.cs#L41) |
| → Unsent (≤ 24 ชม., ลบไฟล์, เลิกปักหมุด) | [MessageService.cs:128](../../src/Messenger.Domain/Services/MessageService.cs#L128), [Message.cs:68](../../src/Messenger.Domain/Entities/Message.cs#L68) |
| โน้ต: ลง / หมดอายุ / ลบ / ตอบกลับ | [NoteService.cs:37](../../src/Messenger.Domain/Services/NoteService.cs#L37), [Note.cs:27](../../src/Messenger.Domain/Entities/Note.cs#L27), [NoteService.cs:52](../../src/Messenger.Domain/Services/NoteService.cs#L52), [:61](../../src/Messenger.Domain/Services/NoteService.cs#L61) |

**หน้า 13 Screen Flow (ฝั่งเว็บ)**
| กล่องบนสไลด์ | ไฟล์ |
|---|---|
| เส้นทางหน้าเว็บทั้งหมด | [App.tsx:26](../../web/src/App.tsx#L26) |
| เข้าสู่ระบบ / สมัคร (+ PIN) | [AuthPages.tsx](../../web/src/pages/AuthPages.tsx), [AppLock.tsx](../../web/src/components/AppLock.tsx) |
| 3 แท็บหลัก | [MainLayout.tsx](../../web/src/pages/MainLayout.tsx), [ConversationList.tsx](../../web/src/components/ConversationList.tsx), [FriendsPanel.tsx](../../web/src/components/FriendsPanel.tsx), [AddFriendSearch.tsx](../../web/src/components/AddFriendSearch.tsx), [RequestsPanel.tsx](../../web/src/components/RequestsPanel.tsx), [NotesBar.tsx](../../web/src/components/NotesBar.tsx) |
| ห้องแชท | [ChatRoom.tsx](../../web/src/pages/ChatRoom.tsx), [Composer.tsx](../../web/src/components/Composer.tsx), [MessageBubble.tsx](../../web/src/components/MessageBubble.tsx) |
| ข้อมูลกลุ่ม / การ์ดโปรไฟล์ / ตั้งค่า | [GroupInfoDialog.tsx](../../web/src/components/GroupInfoDialog.tsx), [UserProfileDialog.tsx](../../web/src/components/UserProfileDialog.tsx), [SettingsDialog.tsx](../../web/src/components/SettingsDialog.tsx) |
| API ที่แต่ละหน้าเรียก | [endpoints.ts](../../web/src/api/endpoints.ts) |
| รับ realtime event ทุกหน้า | [useRealtime.ts](../../web/src/hubs/useRealtime.ts), [chatHub.ts](../../web/src/hubs/chatHub.ts) |

---

## ฟลุ๊ก: หน้า 14–19

**หน้า 14–15 ER Diagram**
| เรื่อง | ไฟล์ |
|---|---|
| ตาราง = entity แต่ละตัว | โฟลเดอร์ [Entities/](../../src/Messenger.Domain/Entities) |
| PK, FK, unique, index, ON DELETE | [EntityConfigurations.cs](../../src/Messenger.Data/Configurations/EntityConfigurations.cs) |
| DbContext (13 ตาราง, snake_case) | [MessengerDbContext.cs](../../src/Messenger.Data/MessengerDbContext.cs) |
| schema ปัจจุบันทั้งหมด | [MessengerDbContextModelSnapshot.cs](../../src/Messenger.Data/Migrations/MessengerDbContextModelSnapshot.cs) |
| ประวัติการสร้างตาราง | [Migrations/](../../src/Messenger.Data/Migrations) (Initial, Notes, ReactionsAndPins, UserNicknames) |
| Sticker 169 รูป 6 ชุด | [StickerSeed.cs](../../src/Messenger.Data/Seed/StickerSeed.cs) |
| เอกสาร ERD | [docs/05-database-erd.md](../05-database-erd.md) |

**หน้า 16–18 REST API (46 endpoints) + SignalR**
| กลุ่ม | ไฟล์ |
|---|---|
| Auth 4 | [AuthController.cs](../../src/Messenger.Api/Controllers/AuthController.cs) |
| Users | [UsersController.cs](../../src/Messenger.Api/Controllers/UsersController.cs) |
| Friends | [FriendsController.cs](../../src/Messenger.Api/Controllers/FriendsController.cs) |
| Conversations + กลุ่ม | [ConversationsController.cs](../../src/Messenger.Api/Controllers/ConversationsController.cs) |
| Messages / Stickers / Files / Notes | [MessagesController.cs](../../src/Messenger.Api/Controllers/MessagesController.cs), [FilesController.cs](../../src/Messenger.Api/Controllers/FilesController.cs), [NotesController.cs](../../src/Messenger.Api/Controllers/NotesController.cs) |
| body ของ request / JSON ที่ตอบกลับ | [Requests.cs](../../src/Messenger.Api/Contracts/Requests.cs), [Dtos.cs](../../src/Messenger.Domain/Dtos/Dtos.cs) |
| error → ProblemDetails 400/401/403/404/409/413 | [ExceptionHandlingMiddleware.cs:46](../../src/Messenger.Api/Middleware/ExceptionHandlingMiddleware.cs#L46) |
| JWT, rate limit 429, hub /hubs/chat | [Program.cs:97](../../src/Messenger.Api/Program.cs#L97), [:146](../../src/Messenger.Api/Program.cs#L146), [:240](../../src/Messenger.Api/Program.cs#L240) |
| SignalR 11 events | [SignalRNotifier.cs](../../src/Messenger.Api/Hubs/SignalRNotifier.cs), [ChatHub.cs](../../src/Messenger.Api/Hubs/ChatHub.cs) |
| ตัวอย่างเรียกจริง / สเปก | [Messenger.Api.http](../../src/Messenger.Api/Messenger.Api.http), [docs/06-api-spec.md](../06-api-spec.md) |

**หน้า 19 Business Rules & Security**
| ข้อบนสไลด์ | ไฟล์ |
|---|---|
| ส่ง 1:1 ได้เฉพาะเพื่อน Accepted + ไม่บล็อก, ห้อง read-only | [MessageService.cs:44](../../src/Messenger.Domain/Services/MessageService.cs#L44) |
| 1 คู่ = 1 friendship / 1 ห้อง (direct_key) | [FriendService.cs:34](../../src/Messenger.Domain/Services/FriendService.cs#L34), [Conversation.cs:41](../../src/Messenger.Domain/Entities/Conversation.cs#L41) |
| กลุ่ม ≥ 2 คน, Owner ออก → โอนสิทธิ์ | [ConversationService.cs:66](../../src/Messenger.Domain/Services/ConversationService.cs#L66), [:167](../../src/Messenger.Domain/Services/ConversationService.cs#L167) |
| Unsend ≤ 24 ชม. | [MessageService.cs:128](../../src/Messenger.Domain/Services/MessageService.cs#L128) |
| ขีดจำกัดความยาว (2000 / 500 / 60 / 50) | [Options.cs](../../src/Messenger.Domain/Options/Options.cs), [MessageService.cs:69](../../src/Messenger.Domain/Services/MessageService.cs#L69), [Note.cs](../../src/Messenger.Domain/Entities/Note.cs), [UserNickname.cs](../../src/Messenger.Domain/Entities/UserNickname.cs) |
| รหัสผ่าน PBKDF2 / refresh SHA-256 หมุนทุกครั้ง | [PasswordHasherAdapter.cs](../../src/Messenger.Api/Infrastructure/PasswordHasherAdapter.cs), [JwtTokenService.cs:46](../../src/Messenger.Api/Infrastructure/JwtTokenService.cs#L46), [AuthService.cs:71](../../src/Messenger.Domain/Services/AuthService.cs#L71) |
| ล็อกอินผิด 5 ครั้งล็อก 5 นาที / rate limit | [User.cs:39](../../src/Messenger.Domain/Entities/User.cs#L39), [Program.cs:146](../../src/Messenger.Api/Program.cs#L146) |
| ทุก endpoint ตรวจว่าเป็นสมาชิกห้อง | [ConversationService.cs:31](../../src/Messenger.Domain/Services/ConversationService.cs#L31) (ข้อความ "You are not a member…") |
| ตรวจชนิดไฟล์จากเนื้อไฟล์จริง / ชื่อไฟล์สุ่ม | [ImageInspector.cs:14](../../src/Messenger.Api/Infrastructure/ImageInspector.cs#L14), [FileStorageService.cs:25](../../src/Messenger.Domain/Services/FileStorageService.cs#L25) |
| ไม่มี secret ใน git | [.env.example](../../.env.example), [.gitignore](../../.gitignore) |
| PIN lock เก็บแค่ hash ในเครื่อง | [store/appLock.ts](../../web/src/store/appLock.ts) |

---

หน้า 22 (ขอบคุณ / Q&A) ไม่มีโค้ดให้ไล่
