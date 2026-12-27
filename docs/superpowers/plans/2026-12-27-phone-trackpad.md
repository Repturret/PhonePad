# PhonePad Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 안드로이드 기기를 USB(테더링) 또는 Wi-Fi로 윈도우 PC의 트랙패드로 쓴다.

**Architecture:** 폰이 터치를 제스처로 판정해 의미 메시지를 TLS/TCP로 보내고, PC 트레이 앱이 `SendInput`으로 실행한다. 판정·프로토콜·페어링 로직은 UI와 OS에 의존하지 않는 코어 모듈(Kotlin `:core`, C# `Core`)에 두어 PC에서 테스트한다.

**Tech Stack:** Kotlin, Jetpack Compose, kotlinx.serialization, JUnit / C# .NET 10, WinForms, System.Text.Json, xUnit / Gradle wrapper, JDK 21

**Spec:** `docs/superpowers/specs/2026-12-27-phone-trackpad-design.md`

## Global Constraints

- Android `minSdk 26`, 패키지 `app.phonepad`, `allowBackup=false`. compileSdk는 설치한 최신 안정판.
- Windows `net10.0` (`App`은 `net10.0-windows`), 배포는 `win-x64` self-contained 단일 파일.
- 탐색 UDP `47800`, 연결 TCP `47801` (TLS, `TCP_NODELAY`), 메시지는 UTF-8 JSON 한 줄, 최대 4096바이트, 프로토콜 버전 `1`.
- 제스처 상수: 탭 ≤200ms·≤10dp, 버튼 떼기 지연 180ms, 세 손가락 스와이프 ≥60dp.
- ping 1초 간격, 3초 무수신이면 끊김. 페어링 모드 2분.
- PC는 토큰의 SHA-256만 저장. 인증 전 입력 메시지는 실행하지 않는다.
- UI 문구는 한국어.
- 도구 설치(JDK, Android SDK)는 이름·출처·크기를 사용자에게 알리고 승인받은 뒤 한다.

## Review Focus

1. 드래그 중 앱이 백그라운드로 가거나 연결이 끊김 → 버튼이 떼어진다 (Task 2, 4).
2. 안드로이드/제조사 시스템 제스처가 터치를 가로챔(`ACTION_CANCEL`) → 클릭 없이 정리된다 (Task 2).
3. 두 손가락 스크롤에서 한 손가락만 먼저 뗌 → 커서·화면이 튀지 않고 우클릭도 나가지 않는다 (Task 2).
4. Wi-Fi↔USB 전환으로 PC 주소가 바뀜 → 저장한 지문으로 다시 찾아 연결한다 (Task 5).
5. 페어링 안 된 기기가 접속 시도 → 사용 중인 연결이 끊기지 않는다 (Task 4).

## File Structure

```
protocol/PROTOCOL.md, protocol/messages.jsonl, protocol/pairing-vector.json
android/core/src/main/kotlin/app/phonepad/core/{gesture,protocol,net}/
android/app/src/main/kotlin/app/phonepad/{ui,data}/
windows/Core/{Protocol,PairingCode,InputTranslator,DeviceStore,Session,Server,Discovery}.cs
windows/App/{Program,SendInputSink,TrayContext,PairingDialog,Settings,SystemSetup}.cs
windows/Core.Tests/, windows/TestHost/
```

---

### Task 1: 개발 환경과 프로토콜 규격

**Files:** Create `.gitignore`, `protocol/*`, `android/` (Gradle wrapper, `settings.gradle.kts`, `:core` JVM 모듈), `windows/PhonePad.sln` (`Core`, `Core.Tests`)

**Interfaces — Produces:** 아래 메시지 표. 이후 모든 Task가 이 이름을 그대로 쓴다. 필드 `t`가 종류.

| 방향 | 메시지 |
|---|---|
| UDP 폰→PC / PC→폰 | `discover{v}` / `here{v,name,port,fp}` |
| 폰→PC 연결 첫 줄 | `hello{v,deviceId,token}` 또는 `pairStart{v,deviceId,deviceName,commit}` |
| PC→폰 | `welcome{name}`, `pairChallenge{nc}`, `paired{token}`, `error{code}` |
| 폰→PC 페어링 | `pairReveal{np}`, `pairConfirm{}` (폰에서 허용을 누름) |
| 폰→PC 입력 | `move{dx,dy}`, `scroll{dx,dy}`, `zoom{d}`, `zoomEnd{}`, `btn{b:"left"\|"right",down}`, `swipe{dir:"up"\|"down"\|"left"\|"right"}` |
| 양방향 | `ping{id}`(폰), `pong{id}`(PC) |

`error.code`: `version`, `auth`, `notPairing`, `pairingFailed`, `rejected`. 거리 단위는 dp(실수), `fp`/`commit`/`np`/`nc`/`token`은 소문자 hex, `np`·`nc`·`token`은 32바이트.

- [ ] **Step 1:** `git init`, `.gitignore`(bin, obj, build, .gradle, local.properties)
- [ ] **Step 2:** JDK 21(`winget`, Microsoft.OpenJDK.21)과 Android command-line tools(developer.android.com)를 승인받아 설치하고 `platform-tools`, 최신 platform·build-tools를 받는다. 확인: `java -version` → 21, `adb version` 성공.
- [ ] **Step 3:** `PROTOCOL.md`(위 표와 페어링 순서), `messages.jsonl`(메시지 종류마다 한 줄 이상), `pairing-vector.json`:
  `fp`=`01`×32, `np`=`02`×32, `nc`=`03`×32, `commit`=`75877bb41d393b5fb8455ce60ecd8dda001d06316496b14dfa7f895656eeca4a`, `code`=`289171`
- [ ] **Step 4:** 빈 프로젝트 생성. 확인: `dotnet test windows/PhonePad.sln`과 `android\gradlew.bat :core:test`가 성공.
- [ ] **Step 5:** Commit `chore: scaffold projects and protocol spec`

### Task 2: 제스처 판정 (`:core/gesture`)

**Files:** Create `gesture/GestureRecognizer.kt`, `gesture/Action.kt`; Test `GestureRecognizerTest.kt`

**Interfaces — Produces:**
```kotlin
data class Finger(val id: Int, val x: Float, val y: Float)          // dp
data class GestureConfig(val tapToClick: Boolean = true, val sensitivity: Float = 1f)
enum class MouseButton { LEFT, RIGHT }; enum class Dir { UP, DOWN, LEFT, RIGHT }
sealed interface Action { Move(dx,dy); Scroll(dx,dy); Zoom(d); ZoomEnd; Button(button, down); Swipe(dir) }
class GestureRecognizer(var config: GestureConfig) {
  fun onFrame(timeMs: Long, fingers: List<Finger>): List<Action>   // 현재 닿아 있는 손가락 전부
  fun onTick(timeMs: Long): List<Action>                           // 지연된 버튼 떼기
  fun cancel(): List<Action>                                       // 눌린 버튼을 떼고 초기화
}
```

판정 규칙 (스펙 "동작 규칙"에 더해):
- 제스처 종류는 접촉 중 최대 손가락 수로 정한다. 손가락이 줄면 모두 뗄 때까지 새 이동을 내지 않는다.
- 한 손가락 이동은 10dp를 넘거나 200ms가 지난 뒤부터 내보내며, 억제한 거리는 버린다. 감도는 `Move`에만 곱한다.
- 두 손가락은 중심 이동 또는 간격 변화가 10dp에 이를 때 정한다. 간격 변화가 더 크면 확대, 아니면 스크롤.
- 버튼 떼기 대기 중에 두 손가락 이상이 닿으면 먼저 뗀다.
- 드래그 중 클릭(스펙 "동작 규칙"): 포인터 손가락(10dp 초과 이동 또는 200ms 경과)이 생긴 뒤 닿은 손가락은 x가 더 작으면 `LEFT`, 아니면 `RIGHT`를 누르고 뗄 때 해제한다. 한 번에 하나만. 이 상태는 모두 뗄 때까지 두·세 손가락 제스처로 바뀌지 않으며, 위의 "최대 손가락 수" 규칙보다 우선한다.

- [ ] **Step 1: 실패하는 테스트 작성** — 각 테스트는 프레임 나열 → 기대 `Action` 목록 전체를 비교한다.

| 테스트 | 기대 |
|---|---|
| `oneFingerDrag_movesAfterSlop` | 30dp 이동 → `Move`만, 슬롭 구간 제외 |
| `tap_pressesThenReleasesOnTick` | 떼면 `Button(LEFT,true)`, +179ms 빈 목록, +180ms `false` |
| `tapThenHoldAndMove_drags` | `true`, `Move`…, 뗄 때 `false` (중간 `false` 없음) |
| `doubleTap_givesDoubleClick` | `true,false,true,false` |
| `tapToClickOff_noButtons` | 빈 목록 |
| `dragPlusLeftTouch_leftButton` / `dragPlusRightTouch_rightButton` | `Move`…, `Button(x,true)`, `Move` 계속, 떼면 `false`; `Scroll` 없음 |
| `clickFingerTwice_twoClicks` | `true,false,true,false` |
| `liftPointerFirst_releasesAndGoesQuiet` | `Button(x,false)`, 이후 남은 손가락은 아무것도 내지 않음 |
| `twoFingerTap_rightClick` | `RIGHT true,false` |
| `twoFingerParallel_scrolls` / `twoFingerApart_zooms` | `Scroll`만 / `Zoom(d>0)`…`ZoomEnd`; 도중에 종류 불변 |
| `liftOneOfTwo_noJumpNoRightClick` | 스크롤 후 한 손가락 뗌 → 추가 `Move`/`Scroll`/`Button` 없음 |
| `threeFingerSwipe_firesOnce` | 200dp 위로 → `Swipe(UP)` 정확히 1개 |
| `cancelDuringDrag_releasesButton` | `cancel()` → `[Button(LEFT,false)]`, 다시 호출하면 빈 목록 |
| `cancelDuringTouch_noClick` | 접촉 중 `cancel()` → 빈 목록 |

- [ ] **Step 2:** `gradlew :core:test` → 컴파일 실패 확인
- [ ] **Step 3:** 위 인터페이스 구현
- [ ] **Step 4:** `gradlew :core:test` → PASS
- [ ] **Step 5:** Commit `feat(android): gesture recognizer`

### Task 3: PC 코어 — 코덱, 페어링 숫자, 입력 변환

**Files:** Create `Core/Protocol.cs`, `Core/PairingCode.cs`, `Core/InputTranslator.cs`; Test `Core.Tests/{CodecTests,PairingCodeTests,TranslatorTests}.cs`

**Interfaces — Produces:**
```csharp
abstract record Msg;  // 표의 메시지마다 record 하나 (Hello, PairStart, Move, Btn ...)
static class Codec { static Msg Decode(string line); static string Encode(Msg m); }  // 실패: ProtocolException
static class PairingCode { static string Compute(byte[] certFp, byte[] np, byte[] nc); static byte[] Commit(byte[] np); }
enum MouseButton { Left, Right }
interface IInputSink { void Move(int dx,int dy); void Wheel(int delta,bool horizontal); void CtrlWheel(int delta);
                       void Button(MouseButton b,bool down); void Chord(params ushort[] virtualKeys); }
enum SwipeAction { TaskView, Desktop, NextApp, PreviousApp, None }
record TranslatorSettings(bool NaturalScroll, double ScrollSpeed, SwipeAction Up, SwipeAction Down, SwipeAction Left, SwipeAction Right);
class InputTranslator(IInputSink sink, Func<TranslatorSettings> settings) { void Apply(Msg m); void ReleaseAll(); }
```

값:
- 페어링 숫자 = `SHA256(fp||np||nc)` 앞 4바이트(big-endian, unsigned) mod 1,000,000, 6자리 0 채움.
- 이동: 1dp = 1 마우스 단위, 소수점 누적.
- 스크롤: 휠 = dp × 3 × 속도. 자연 스크롤(기본 켜짐)에서 세로 = `+dy`, 가로 = `-dx`. 끄면 부호 반대.
- 확대: 40dp마다 `CtrlWheel(±120)` 한 번, 나머지 누적, `zoomEnd`에서 0으로.
- 스와이프 기본값: Up=TaskView(Win+Tab), Down=Desktop(Win+D), Left=NextApp(Alt+Shift+Tab), Right=PreviousApp(Alt+Tab). `Chord`는 누름·뗌을 한 번의 `SendInput`으로 보낸다(`CtrlWheel`도 같음).

- [ ] **Step 1: 실패하는 테스트 작성**

```csharp
// CodecTests: protocol/messages.jsonl 모든 줄이 Decode→Encode 후 JSON 동등
// "{", {"t":"nope"}, {"t":"move","dx":"a","dy":0}, {"t":"move","dx":1e999,"dy":0} → ProtocolException
Assert.Equal("289171", PairingCode.Compute(fp, np, nc));
// TranslatorTests (FakeSink)
// Move(0.4,0) 5회 → 합계 정확히 2
// Scroll(0,-40) natural → Wheel(-120,false); natural=false → Wheel(+120,false)
// Zoom(39) → 호출 없음; 이어서 Zoom(1) → CtrlWheel(120)
// Swipe up → Chord(0x5B, 0x09); SwipeAction.None → 호출 없음
// Btn(left,true); ReleaseAll() → Button(Left,false) 1회; 다시 호출해도 추가 없음
// Btn(left,false) 를 누른 적 없이 → 호출 없음
```

- [ ] **Step 2:** `dotnet test windows/PhonePad.sln` → 실패 확인
- [ ] **Step 3:** 구현
- [ ] **Step 4:** 같은 명령 → PASS
- [ ] **Step 5:** Commit `feat(windows): protocol, pairing code, input translation`

### Task 4: PC 코어 — 인증, 세션, 서버, 탐색

**Files:** Create `Core/{DeviceStore,Session,Server,Discovery}.cs`, `TestHost/Program.cs`; Test `Core.Tests/{DeviceStoreTests,SessionTests,ServerTests}.cs`

**Interfaces — Consumes:** Task 3 전부. **Produces:**
```csharp
class DeviceStore(string path) { string Issue(string deviceId,string name); bool Verify(string deviceId,string token);
                                 IReadOnlyList<Device> List(); void Remove(string deviceId); }
interface IPairingUi { bool IsPairingOpen { get; } Task<bool> ConfirmAsync(string deviceName,string code,CancellationToken ct); void ClosePairing(); }
class Server(X509Certificate2 cert, DeviceStore store, IPairingUi ui, InputTranslator translator, string pcName, int port = 47801)
  { Task RunAsync(CancellationToken ct); int BoundPort { get; } event Action<string?>? ConnectedDeviceChanged; }
class Discovery(string pcName, byte[] certFp, int tcpPort, int udpPort = 47800) { Task RunAsync(CancellationToken ct); }
```
`Session(Stream, …)`은 TLS와 분리해 임의의 스트림으로 테스트한다. 페어링 성공(`paired`)은 폰의 `pairConfirm`과 PC의 `ConfirmAsync == true`가 **둘 다** 있어야 하며, 그 뒤 같은 연결이 인증 상태가 된다.

`TestHost`: 가짜 sink(콘솔 출력), 자동 승인 UI, 임시 인증서로 `Server`를 띄우고 `PORT=<n> CODE=<페어링 숫자>`를 출력한다.

- [ ] **Step 1: 실패하는 테스트 작성** (이름 → 단언)
  - `storedFileHasNoRawToken`, `verifyAfterReload`, `removedDeviceFailsVerify`
  - `inputBeforeAuth_closesAndSinkUntouched`
  - `badToken_errorAuth`, `wrongVersion_errorVersion`
  - `pairingClosed_errorNotPairing`, `revealNotMatchingCommit_errorPairingFailed`
  - `pcRejects_errorRejected_noTokenStored`, `phoneNeverConfirms_noTokenStored`
  - `lineOver4096_closes`, `invalidJson_closes`
  - `disconnectWhileButtonDown_releases`, `silent3Seconds_releasesAndCloses` (시간은 `TimeProvider`로 주입)
  - `newAuthedClientReplacesOld_releasesOldButtons`
  - `unauthedClientDoesNotKickActive`
  - `ping_getsPong`
- [ ] **Step 2:** `dotnet test` → 실패 확인
- [ ] **Step 3:** 구현. 인증 전 동시 연결은 4개, 인증 제한 시간은 5초(페어링은 2분).
- [ ] **Step 4:** `dotnet test` → PASS
- [ ] **Step 5:** Commit `feat(windows): sessions, pairing, server, discovery`

### Task 5: 안드로이드 코어 — 프로토콜, 페어링, 클라이언트

**Files:** Create `core/protocol/{Message,Codec,PairingCode}.kt`, `core/net/{Discovery,PadClient,Reconnector}.kt`; Test `CodecTest.kt`, `PairingCodeTest.kt`, `ReconnectorTest.kt`, `LiveServerTest.kt`

**Interfaces — Consumes:** Task 2 `Action`, Task 4 `TestHost`. **Produces:**
```kotlin
data class Host(val name: String, val address: String, val port: Int, val fp: String)
data class Paired(val fp: String, val token: String, val name: String, val lastAddress: String)
suspend fun discover(timeoutMs: Long = 1000): List<Host>     // 모든 인터페이스의 브로드캐스트 주소
class PadClient {
  suspend fun connect(host: Host, paired: Paired): Result<Unit>     // 인증서 지문 불일치 → 실패
  suspend fun pair(host: Host, deviceId: String, deviceName: String,
                   showCode: suspend (String) -> Boolean): Result<Paired>
  fun send(action: Action); fun close(); val connected: StateFlow<Boolean>
  val rttMs: StateFlow<Long?>                 // 최근 ping 왕복의 중앙값
}
// 1초마다 ping, 3초 무수신이면 스스로 닫는다. error{version}은 "업데이트 필요"로 구분해 실패시킨다.
class Reconnector(discover, connect) { suspend fun run(paired: Paired) }  // 끊기면 1,2,4초(최대 4초) 간격 재시도
```
`send`는 호출 순서대로 전송하고 UI 스레드를 막지 않는다. 대기 중인 연속 `Move`는 합쳐서 밀림을 막는다.

- [ ] **Step 1: 실패하는 테스트 작성**
  - `messages.jsonl` 전 줄 왕복, `pairing-vector.json`의 `commit`·`code` 일치
  - `picksHostByFingerprint_notByAddress`: 주소가 바뀐 같은 지문 → 연결, 같은 주소의 다른 지문 → 연결 안 함
  - `fallsBackToLastAddress_whenDiscoveryEmpty`
  - `queuedMovesAreMerged_buttonOrderKept`
  - `LiveServerTest` (`-Dphonepad.host`가 있을 때만): 페어링 → 표시 숫자 = TestHost 출력, 재접속 인증, 지문이 다르면 실패
- [ ] **Step 2:** `gradlew :core:test` → 실패 확인
- [ ] **Step 3:** 구현
- [ ] **Step 4:** `dotnet run --project windows/TestHost`를 켜고 `gradlew :core:test -Dphonepad.host=127.0.0.1:<PORT>` → PASS (LiveServerTest가 skip이 아닌지 확인)
- [ ] **Step 5:** Commit `feat(android): protocol and client`

### Task 6: PC 트레이 앱

**Files:** Create `windows/App/{App.csproj,Program,SendInputSink,TrayContext,PairingDialog,Settings,SystemSetup}.cs`; Test `Core.Tests` 대신 수동 확인

**Interfaces — Consumes:** Task 3·4의 `IInputSink`, `IPairingUi`, `Server`, `Discovery`, `DeviceStore`, `TranslatorSettings`.

요구:
- 데이터는 `%APPDATA%\PhonePad\` (인증서 pfx는 DPAPI 보호, `devices.json`, `settings.json`). 손상된 설정 파일은 기본값으로 시작한다.
- 트레이 메뉴: 연결 상태, `새 기기 페어링`, `등록 기기`(삭제 시 현재 연결도 끊음), `설정`(자연 스크롤, 속도 0.25–3, 스와이프 4방향, 시작 시 자동 실행 = HKCU Run), `관리자로 다시 시작`, `종료`.
- 첫 실행: 리스닝 **전에** 관리자 승인으로 방화벽 규칙 추가(TCP 47801, UDP 47800, 해당 exe, `remoteip=localsubnet`, `profile=any`). 거부하면 안내 후 메뉴에서 다시 시도.
- 단일 인스턴스. 포트 사용 중이면 메시지를 띄우고 종료. 종료 시 `ReleaseAll()`.

- [ ] **Step 1:** 구현 (`SendInputSink`는 `SendInput` P/Invoke)
- [ ] **Step 2:** 확인: `dotnet publish windows/App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true` 성공
- [ ] **Step 3:** 실행해서 트레이 메뉴, 방화벽 규칙(`netsh advfirewall firewall show rule name=PhonePad`), 재실행 시 중복 실행 안 됨을 확인. 방화벽 변경은 사용자 승인 후.
- [ ] **Step 4:** Commit `feat(windows): tray app`

### Task 7: 안드로이드 앱

**Files:** Create `android/app/` — `MainActivity.kt`, `ui/{TrackpadScreen,ConnectScreen,SettingsScreen}.kt`, `data/Prefs.kt`, `AndroidManifest.xml`

**Interfaces — Consumes:** `GestureRecognizer`, `PadClient`, `Reconnector`, `discover`, `Paired`.

요구:
- 터치 화면: 검은 전체 화면 + 상단 상태/설정 버튼. `MotionEvent`(과거 샘플 포함)를 dp `Finger`로 바꿔 `onFrame`, 16ms 주기 `onTick`. `ACTION_CANCEL`, `onStop`, 연결 끊김에서 `cancel()`. `onStop`에서 연결을 닫고 `onStart`에서 재연결.
- 시스템 뒤로가기 가장자리 제스처는 터치 영역에서 제외 요청, 몰입 모드, 연결 중 `FLAG_KEEP_SCREEN_ON`.
- 연결 화면: 검색 목록, IP 직접 입력, 6자리 숫자와 `허용/취소`, `USB 테더링 설정 열기` 버튼과 "PC가 모바일 데이터를 사용할 수 있음" 안내.
- 설정: 감도 0.5–3, 탭으로 클릭, 등록 PC 삭제, 현재 왕복 시간(`rttMs`) 표시.
- 버전 불일치는 "앱과 PC 프로그램을 업데이트하세요"로 표시.
- 권한은 `INTERNET`, `ACCESS_NETWORK_STATE`만.

- [ ] **Step 1:** 구현
- [ ] **Step 2:** 확인: `gradlew :core:test :app:assembleDebug` → BUILD SUCCESSFUL, APK 생성
- [ ] **Step 3:** 실기기 또는 에뮬레이터에 설치해 페어링 화면까지 확인 (에뮬레이터는 `10.0.2.2` 직접 입력)
- [ ] **Step 4:** Commit `feat(android): trackpad app`

### Task 8: 실기기 검증과 README

**Files:** Create `README.md`

- [ ] **Step 1:** README: 설치(APK, exe), 페어링, USB 테더링 사용법과 데이터 주의, 알려진 제한
- [ ] **Step 2:** 실기기로 Wi-Fi와 USB 각각: 스펙 "동작 규칙" 표 전 행, 드래그 중 앱 전환·케이블 뽑기 후 버튼 해제, Wi-Fi↔USB 전환 재연결
- [ ] **Step 3:** ping 왕복 중앙값 기록(목표 ≤20ms), USB 테더링 때 PC의 기본 경로 확인(`Get-NetRoute -DestinationPrefix 0.0.0.0/0`) 후 README에 반영
- [ ] **Step 4:** Commit `docs: readme and device verification`
