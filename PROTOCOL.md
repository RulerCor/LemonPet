# LemonPet client protocol v1

实现自己的主机时，请把设备视为能读取本人会话的受信任终端。桌宠使用 HTTPS POST 和 UTF-8 JSON。普通设备需要配对、状态、互动与聊天四个接口。设备管理只应授权给主机本地管理员。

## Transport

Send a UTF-8 JSON object to `https://host:port/v1/{method}` over TLS 1.2. Use `Content-Type: application/json` and `Authorization: Bearer <token>`. Return HTTP 200 with a JSON object on success. Reject invalid credentials with 401, denied access with 403 and conflicting requests with 409. Redirects are disabled.

An invitation starts with `lemonpet:` followed by unpadded base64url of UTF-8 JSON containing three strings.

| Field | Value |
| --- | --- |
| url | HTTPS origin with explicit port, no path or user information |
| pin | Lowercase hexadecimal SHA-256 of the leaf certificate DER |
| token | 32 random bytes encoded as unpadded base64url |

Deliver invitations over a trusted channel. Expire invitations after five minutes and consume them atomically. Require long-lived device tokens for all methods except pairing. Revoke credentials on the server. Never trust a device name as identity.

## Device methods

- `pair` takes a string `name` and returns a new string `token` with the same encoding as the invitation token.
- `state` takes an empty object. Return the object below. Times use Unix milliseconds. Messages are ordered oldest first. The client polls approximately every two seconds.
- `touch` takes an integer `face` and returns an empty object. Allow only 1, 3, 8, 15, 26, 28, 29, 30, 31 or 32. Expose that reaction briefly in state.
- `chat` takes a lowercase 32-digit hexadecimal `id` and a string `text` up to 2,000 UTF-16 code units. Serialize requests, deduplicate IDs and append both sides to shared history. Return a boolean `answered` when finished. The client waits up to 200 seconds and does not automatically resend.

```json
{
  "admin": false,
  "busy": false,
  "paused": false,
  "activity": "自由安排",
  "messages": [{"role": "user", "text": "你好", "at": 1767225600000},
               {"role": "assistant", "text": "你好呀", "at": 1767225601000}],
  "reaction": {"face": 0, "until": 0}
}
```

## Optional local administration

Restrict these methods to a local administrator credential on loopback. Remote devices must never grant themselves access.

| Method | Request | Response |
| --- | --- | --- |
| manage | Empty object | `addresses` array of IPv4 strings, current `ip`, integer `port`, `devices` array of objects with `id`, `name`, `at` |
| invite | Local bind `ip`, advertised HTTPS `url` | String `code` |
| revoke | Device `id` | Empty object |
| disable | Empty object | Empty object after closing remote access and revoking devices |

To provision a compatible client directly, write the UTF-8 JSON with `url`, `pin` and a persistent device `token` to `%LOCALAPPDATA%\LemonPet\device.bin` protected with Windows DPAPI CurrentUser and null additional entropy. Keep secrets out of command-line arguments and logs.
