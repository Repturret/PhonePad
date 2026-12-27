# PhonePad 프로토콜 v2

- 탐색: UDP 47800. 연결: TLS over TCP 47801, `TCP_NODELAY`.
- 메시지: UTF-8 JSON 한 줄(`\n` 종료), 최대 4096바이트. 필드 `t`가 종류. 예시는 `messages.jsonl`.
- 거리 단위는 dp(실수). `fp`/`commit`/`np`/`nc`/`token`은 소문자 hex. `np`·`nc`·`token`은 32바이트.

| 방향 | 메시지 |
|---|---|
| UDP 폰→PC / PC→폰 | `discover{v}` / `here{v,name,port,fp}` |
| 폰→PC 연결 첫 줄 | `hello{v,deviceId,token}` 또는 `pairStart{v,deviceId,deviceName,commit}` |
| PC→폰 | `welcome{name}`, `pairChallenge{nc}`, `paired{token}`, `error{code}`, `config{orientation}` |
| 폰→PC 페어링 | `pairReveal{np}`, `pairConfirm{}` |
| 폰→PC 입력 | `touch{time,fingers:[{id,x,y}],w,h}`, `touchCancel{}` |
| 양방향 | `ping{id}`(폰), `pong{id}`(PC) |

`error.code`: `version`, `auth`, `notPairing`, `pairingFailed`, `rejected`.

`config`는 `welcome`/`paired` 직후와 PC에서 설정을 저장할 때 보낸다. `orientation`: `auto`, `portrait`, `landscape`, `portraitReverse`, `landscapeReverse`.

## 입력

폰은 제스처를 해석하지 않는다. `touch`는 그 순간 닿아 있는 모든 손가락(최대 10)이며, 모두 떼면 빈 목록을 보낸다. `x`,`y`,`w`,`h`는 dp, `time`은 폰의 단조 시계(ms)이고 PC는 탭·드래그 판정에 도착 시각이 아니라 이 값을 쓴다. `touchCancel`은 누른 것을 모두 버튼 없이 되돌린다. 전송이 밀리면 폰은 같은 손가락 구성의 중간 프레임을 버릴 수 있다(첫 프레임과 최신 프레임은 유지).

## 페어링

1. PC가 페어링 모드일 때 폰이 `pairStart`(`commit` = SHA-256(np))를 보낸다.
2. PC가 `pairChallenge{nc}`.
3. 폰이 `pairReveal{np}`. PC는 해시를 확인한다.
4. 양쪽이 SHA-256(fp ‖ np ‖ nc) 앞 4바이트(big-endian, unsigned) mod 1,000,000을 6자리로 표시한다. `fp`는 서버 인증서 DER의 SHA-256.
5. 폰에서 허용하면 `pairConfirm`. PC에서도 허용해야 `paired{token}`. 이 연결은 곧바로 인증 상태가 된다.

`pairChallenge`를 보낸 뒤 페어링이 성공이나 PC의 거절로 끝나지 않으면 PC는 페어링 모드를 닫는다 (시도는 한 번).

예제값은 `pairing-vector.json`.

## 연결 유지

폰은 0.5초마다 `ping`. PC는 1.5초 무수신이면 눌린 버튼을 떼고 연결은 유지한다. 8초 무수신이면 양쪽 모두 연결을 닫는다.
