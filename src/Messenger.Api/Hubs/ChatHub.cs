// ============================================================================
// ChatHub.cs — SignalR Hub ที่ path "/hubs/chat" (ต้องล็อกอินด้วย JWT)
// จัดการการเชื่อมต่อ realtime ของผู้ใช้:
//  1) OnConnectedAsync    : บันทึกออนไลน์, เข้ากลุ่ม user:{id} และ conv:{id} ทุกห้องที่เป็นสมาชิก, แจ้งเพื่อนว่าออนไลน์
//  2) OnDisconnectedAsync : ลบ connection; ถ้าหลุดครบทุกแท็บ → อัปเดต last_seen_at และแจ้งเพื่อนว่าออฟไลน์
//  3) Typing              : รับสัญญาณ "กำลังพิมพ์" จาก client แล้วส่งต่อให้สมาชิกคนอื่นในห้อง (ไม่บันทึกลง DB)
// ============================================================================
using Messenger.Api.Infrastructure;
using Messenger.Api.Realtime;
using Messenger.Domain.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Messenger.Api.Hubs;

[Authorize]
public sealed class ChatHub(
    PresenceTracker presence,
    IConversationService conversations,
    IFriendService friends,
    IUserService users,
    ILogger<ChatHub> logger) : Hub
{
    private Guid CurrentUserId => Context.User!.GetUserId();

    public override async Task OnConnectedAsync()
    {
        var userId = CurrentUserId;
        var ct = Context.ConnectionAborted;

        // เพิ่ม connection ใน PresenceTracker (คืน true ถ้าเป็นแท็บแรกของ user นี้)
        var first = presence.Connect(userId, Context.ConnectionId);
        // เข้า SignalR Group ประจำตัวผู้ใช้ (รับแจ้งเตือนส่วนตัว เช่น คำขอเพื่อน, ห้องใหม่)
        await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.User(userId), ct);
        // เข้า SignalR Group ของทุกห้องแชทที่เป็นสมาชิกอยู่ (รับ event ระดับห้อง เช่น Unsend, Read, Reaction, Typing)
        foreach (var convId in await conversations.ListConversationIdsAsync(userId, ct))
            await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Conversation(convId), ct);

        // แจ้งเพื่อนว่าออนไลน์เฉพาะตอนเปลี่ยนสถานะจากออฟไลน์ → ออนไลน์ (เปิดแท็บแรก)
        if (first) await BroadcastPresenceAsync(userId, true, ct);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = CurrentUserId;
        // Disconnect คืน true เฉพาะตอนที่แท็บสุดท้ายของ user นี้ปิดลง (ออฟไลน์จริง)
        if (presence.Disconnect(userId, Context.ConnectionId))
        {
            try
            {
                await users.MarkSeenAsync(userId); // บันทึก users.last_seen_at
                await BroadcastPresenceAsync(userId, false, CancellationToken.None);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Failed to finalize disconnect for user {UserId}", userId);
            }
        }
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Client -> server. Silently ignored unless the caller is an active member.</summary>
    public async Task Typing(Guid conversationId)
    {
        var userId = CurrentUserId;
        // ตรวจสิทธิ์ก่อนเสมอว่าเป็นสมาชิกห้องนี้จริง แล้วส่ง UserTyping ให้คนอื่นในห้อง (ไม่ส่งกลับหาตัวเอง)
        if (!await conversations.IsMemberAsync(userId, conversationId, Context.ConnectionAborted)) return;
        await Clients.OthersInGroup(HubGroups.Conversation(conversationId))
            .SendAsync(HubEvents.UserTyping, new { conversationId, userId });
    }

    private async Task BroadcastPresenceAsync(Guid userId, bool isOnline, CancellationToken ct)
    {
        var friendIds = await friends.GetFriendIdsAsync(userId, ct);
        if (friendIds.Count == 0) return;
        await Clients.Groups(friendIds.Select(HubGroups.User).ToList())
            .SendAsync(HubEvents.PresenceChanged, new { userId, isOnline }, ct);
    }
}
