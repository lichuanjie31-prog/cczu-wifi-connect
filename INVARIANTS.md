# Formal Invariants, Proofs & Counterexamples

This document catalogs every implicit invariant in **CCZU-CMCC 一键校园网 (v2)**, records either a formal proof of soundness or a concrete counterexample discovered in v1 (and how v2 resolves it), and links each invariant to its executable property test in `tests/CczuWifiConnect.Tests/BugPropertyTests.cs`.

---

## I1. RFC 4632 CIDR Host IP Validity (`NetworkNative.IsUsableCampusIpv4`)

- **Statement**: For every IPv4 address $a \in \{0,\dots,255\}^4$ represented as big-endian 32-bit integer $v$ and prefix length $p \in [1, 32]$, `IsUsableCampusIpv4(a, p)` holds iff:
  1. $a \notin \{0/8,\; 127/8,\; 169.254/16,\; 198.18/15,\; 224.0.0.0/3\}$; and
  2. When $1 \le p \le 30$, $v \notin \{v \mathbin{\&} M_p,\; (v \mathbin{\&} M_p) \mid \neg M_p\}$ where $M_p = \texttt{0xFFFFFFFF} \ll (32 - p)$.
- **v1 Counterexample (real outage on 2026-12-04)**: v1 assumed $p = 24$ by rejecting $b_3 \in \{0, 255\}$ and `EndsWith(".1")`. Campus DHCP leased `172.29.212.1/21` (`255.255.248.0`, gateway `172.29.208.1`), which is a valid interior host IP in `172.29.208.0/21` (`172.29.208.1`–`172.29.215.254`), causing a false DHCP timeout.
- **v2 Proof**:
  - For $p \in [1, 30]$, $s = 32 - p \in [2, 31]$. In C# `uint` shifts, $s \mathbin{\&} 31 = s$, so $M_p = \sim 0\text{u} \ll s$ has exactly $p$ leading 1-bits and $s$ trailing 0-bits (no shift-wrap UB).
  - Let $h = v \mathbin{\&} \neg M_p \in [0, 2^s - 1]$. Since $s \ge 2$, $2^s - 1 \ge 3 > 0$, so `network` ($h = 0$) and `broadcast` ($h = 2^s - 1$) are distinct, and $v \notin \{\text{network}, \text{broadcast}\} \iff 0 < h < 2^s - 1$.
  - For $p \in \{31, 32\}$ (RFC 3021 point-to-point and host routes), no separate network/broadcast exists, so the check returns `false` (valid). $\blacksquare$
- **Enforced by**: `P1.CIDR_RFC4632_ExactHostValidity` (2,000 random cases) & `P1b.Regression_172_29_212_1_Slash21`.

---

## I2. Hardware WLAN Identity Dominates Virtual-NIC Heuristics (`NetworkNative.ShouldSkipAsVirtual`)

- **Statement**: If an adapter's GUID equals the hardware interface GUID returned by `wlanapi.dll` (`isExactWlan == true`), it MUST NEVER be discarded as a virtual NIC regardless of its user-assigned friendly name.
- **v1 Counterexample**: v1 applied `VirtualNicRegex` (`meta|tap|clash|...`) before checking `isExactWlan`. A user renaming their Wi-Fi adapter to `"Meta-WiFi"` or `"Tap-WLAN"` had their physical NIC silently filtered out.
- **v2 Proof**: `ShouldSkipAsVirtual(true, _, _, _)` short-circuits via `!isExactWlan && ...` to `false`. For non-WLAN adapters, `ifType == 131` (Tunnel) or regex match returns `true`. $\blacksquare$
- **Enforced by**: `P9.HardwareWlanGuid_NeverMarkedVirtual`.

---

## I3. Clash Fake-IP Exclusion & Proxy Bypass (`NetworkNative.IsFakeIp` + Raw Bound Socket)

- **Statement**:
  1. `IsFakeIp(a)` is `true` iff $a \in 198.18.0.0/15$ ($b_0 = 198 \land b_1 \in \{18, 19\}$), and `IsFakeIp(a) => !IsUsableCampusIpv4(a, _)`.
  2. All portal HTTP requests bypass system proxy settings (`127.0.0.1:7897`) and bind source egress to the physical WLAN IPv4.
- **Proof**: Raw TCP `Socket` in `PortalProtocol.SendRawHttpGetAsync` connects directly to the numeric/resolved `IPEndPoint` after `sock.Bind(new IPEndPoint(localIp, 0))` — system proxy registry settings are never consulted at any layer. $\blacksquare$
- **Enforced by**: `P2.ClashFakeIp_ExactRange` & `P12.E2E_MockDrCom_DirectSocket_ProxyBypass`.

---

## I4. UTF-8 / GB18030 Encoding Fidelity (`PortalProtocol.DecodePortalBytes`)

- **Statement**: For Chinese Dr.COM portal messages encoded without an explicit `charset` header, both UTF-8 and GB18030 payloads decode back to the original Chinese string.
- **v1 Counterexample (mathematical byte-space overlap!)**: Every 2-byte UTF-8 sequence `[0xC2..0xDF][0x80..0xBF]` maps to `U+0080..U+07FF` and overlaps the 2-byte GBK space `[0x81..0xFE][0x40..0xFE]`. Concrete counterexamples found both analytically and by property test `P4`:
  - GBK `"没全"` (`0xC3 0xBB 0xC8 0xAB`) is valid UTF-8 `"ûȫ"` (`U+00FB U+022B`).
  - GBK `"证校"` (`0xD6 0xA4 0xD0 0xA3`) is valid UTF-8 `"֤У"` (`U+05A4` Hebrew + `U+0423` Cyrillic) — discovered live by `P4` case #81!
- **v2 Resolution**: When strict UTF-8 succeeds with zero CJK characters but contains 2-byte UTF-8 code points in the complete overlap band `U+0080..U+07FF` and GB18030 decodes the identical bytes into valid CJK/error characters, v2 selects GB18030.
- **Base64 Random-Token Counterexample**: Property test `P3` case #205 also discovered that random 16-char ASCII `"pLDqCoKPU4mNSW2z"` Base64-decodes under GB18030 to random Hiragana + CJK + `\n` (`"ぐ?\n倧S墠Im?"`). Restricting decoded error characters strictly to CJK + safe ASCII/CJK punctuation (`IsValidErrorChar`) eliminates false-positive corruption.
- **Enforced by**: `P4.Utf8_Gbk_CollisionDecoding` (400 random cases drawn directly from the collision alphabet `{全, 权, 劝, 泉, 确, 缺, 群, 然, 染, 没, 每}`).

---

## I5. JSONP Slicing & Base64 Error Decoding (`PortalProtocol.ParsePortalJsonp` / `TryDecodeBase64Error`)

- **Statement**:
  1. Any JSON object payload wrapped in `callback(...)`, raw JSON `{...}`, or trailing JS comments `/*...*/`, including messages containing `(`, `)`, `;`, parses to its exact `(result, ret_code, msg)` triple.
  2. Base64-encoded error messages in **either UTF-8 or GB18030** decode cleanly, while plain ASCII error words are never turned into mojibake.
- **v1 Counterexamples**:
  - `dr1003({"result":"1","msg":"ok"}); /* comment */` failed v1's regex `\)\s*;?\s*$`.
  - Base64-encoded GBK error `"w9zC67T6zvE="` (`"密码错误"`) failed v1's UTF-8-only Base64 decoder.
- **v2 Resolution**: Zero-regex first-`{` / last-`}` slicer + unified `DecodePortalBytes(raw, null)` inside `TryDecodeBase64Error`.
- **Enforced by**: `P3.Base64Error_RoundTripAndNoFalsePositive` & `P7.JsonpParse_And_ClassifySoundness`.

---

## I6. Mutual Exclusion & Totality of Portal Outcome Classification (`PortalProtocol.ClassifyPortalResponse`)

- **Statement**: Every `(result, retCode, msg)` maps to exactly one `PortalOutcome ∈ {Success, AlreadyOnline, CredentialError, Failure}`, and error messages containing the English word `"already"` outside online-session context MUST NOT be misclassified as `AlreadyOnline`.
- **v1 Counterexample**: `(result="0", ret_code="1", msg="user already locked")` triggered v1's `msg.Contains("already")` check and reported a **false-positive success (`AlreadyOnline`)**!
- **v2 Resolution**: Narrowed match to `"already online"`, `"already logged"`, `"已经在线"`, `"已在线"`, and `ret_code == "2"`. Enum return guarantees mutual exclusion and totality by construction. $\blacksquare$
- **Enforced by**: `P7.JsonpParse_And_ClassifySoundness`.

---

## I7. Config Normalization Idempotence & URI Safety (`AppConfig.Normalize`)

- **Statement**: For all `AppConfig` states $c$ (including `null` fields, URLs with schemes/ports/paths, out-of-range integers):
  1. **Idempotence**: $\text{Normalize}(\text{Normalize}(c)) = \text{Normalize}(c)$.
  2. **URI Safety**: `Uri.TryCreate($"http://{c.PortalHost}:{c.PortalApiPort}/eportal/", UriKind.Absolute, out _)` is ALWAYS `true`.
  3. **Bounds**: `PortalPagePort, PortalApiPort ∈ [1, 65535]`, `AutoCloseSeconds ∈ [0, 60]`.
- **v1 Counterexample**: Pasting `http://211.103.11.101:1028/` into Settings caused v1 to build `http://http://211.103.11.101:1028/:801/eportal/`, throwing `UriFormatException`.
- **v2 Proof**: `SanitizeHost` strips scheme/port/path via `Uri.TryCreate` and falls back to `DefaultPortalHost` on whitespace/empty; ports and `AutoCloseSeconds` are clamped into closed intervals; applying the same projection a second time is a fixed point. $\blacksquare$
- **Enforced by**: `P5.ConfigNormalize_IdempotentAndSafeHost`.

---

## I8. Secret Non-Leakage in Logs (`AppLogger.Redact`)

- **Statement**: For any non-empty password $p$, neither $p$ nor `Uri.EscapeDataString(p)` appears in `AppLogger.Redact(line)` when embedded in query-string parameters (`user_password=...`, `password=...`, `upass=...`) or JSON fields (`"password":"..."`).
- **v1 Counterexample**: Passwords containing `)` or `"` truncated v1's regex `[^&\s)'"]+` early and leaked the suffix; JSON `"password":"secret"` was completely unredacted.
- **v2 Resolution**: Query-string regex matches `[^&\s]+` (and URL-escaped values never contain `&` or whitespace) + dedicated JSON string redaction regex.
- **Enforced by**: `P6.LoggerRedact_NeverLeaksPassword`.

---

## I9. Redirect Parameter Sanitization (`PortalProtocol.ApplyRedirectParams`)

- **Statement**: Parsing an untrusted AC redirect URL NEVER replaces a valid local IP with an unusable/fake/invalid IP, NEVER accepts probe domains (`miui.com`, `msftconnecttest.com`, `msn.com`, `microsoft.com`) as the portal host, and ALWAYS produces a 12-hex-character `UserMac`.
- **v1 Counterexample**: `wlanuserip=0.0.0.0` or `wlanuserip=169.254.1.2` passed v1's `!IsFakeIp` guard and overwrote the valid campus IP; `wlanusermac=undefined` passed through unsanitized.
- **v2 Resolution**: Requires `IPAddress.TryParse` + `NetworkNative.IsUsableCampusIpv4`; `SanitizeMac` strictly validates 12 ASCII hex digits or falls back to `"000000000000"`.
- **Enforced by**: `P8.RedirectSanitization_PreservesValidIpAndMac`.

---

## I10. Raw HTTP/1.1 Framing & WLAN XML Round-Trip

- **Statements**:
  1. `ParseHttpResponse` faithfully decodes `Content-Length`, `Transfer-Encoding: chunked` (with arbitrary splits and chunk extensions), and EOF close-delimited responses (`P10.RawHttp11_FramingExactRoundTrip`).
  2. `BuildOpenProfileXml(ssid)` produces valid Windows WLAN XML whose `<name>` and `<hex>` elements round-trip exactly for all valid 1–32 UTF-8 byte SSIDs (`P11.WlanProfileXml_RoundTripAndLengthBound`).
- **State Machine Termination (`Connector.ConnectAsync`)**: Every loop has a strict monotonic `Environment.TickCount64` deadline (`10s` WLAN, `8s` DHCP, `3.5s` stale-IP refresh) + cooperative `CancellationToken` cancellation, guaranteeing bounded termination into `{Connected, Failed, Idle}`.
