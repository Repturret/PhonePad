# PhonePad

안드로이드 폰/태블릿을 윈도우 PC의 트랙패드로 씁니다. Wi-Fi와 USB(테더링)를 지원합니다.

## 설치

1. **PC:** `PhonePad.exe`를 원하는 폴더에 두고 실행합니다. 첫 실행 때 방화벽 규칙 추가를 묻습니다 (관리자 승인, 같은 서브넷만 허용).
2. **폰:** `PhonePad.apk`를 옮겨 설치합니다 ("출처를 알 수 없는 앱" 허용 필요). Android 8.0 이상.

## 연결

1. PC 트레이 아이콘 → **새 기기 페어링** (등록 기기가 없으면 자동으로 열림).
2. 폰 앱에서 PC를 고릅니다. 목록에 없으면 PC의 IP 주소를 입력합니다.
3. 양쪽에 같은 6자리 숫자가 보이면 **폰과 PC 모두** 허용합니다.

다음부터는 앱을 열면 자동으로 연결됩니다.

**USB:** 케이블을 꽂고 폰에서 "USB 테더링"을 켠 뒤 앱을 엽니다.
테더링 중에는 PC의 인터넷 트래픽이 폰의 **모바일 데이터**로 나갈 수 있습니다. 데이터 요금에 주의하세요.

## 조작

| 손가락 | 동작 | 결과 |
|---|---|---|
| 1 | 드래그 | 포인터 이동 |
| 1+1 | 드래그 중 다른 손가락으로 **왼쪽** 터치 | 좌클릭 (누르고 있으면 드래그) |
| 1+1 | 드래그 중 다른 손가락으로 **오른쪽** 터치 | 우클릭 |
| 2 | 드래그 | 휠 (세로/가로) |
| 1 | 탭 / 탭 후 바로 대고 끌기 | 좌클릭 / 드래그 |
| 2 | 탭 | 우클릭 |
| 2 | 벌리기·오므리기 | 확대·축소 (Ctrl+휠) |
| 3 | 위 / 아래 | 작업 보기 / 바탕 화면 |
| 3 | 왼쪽 / 오른쪽 | Alt+Shift+Tab / Alt+Tab |

"왼쪽/오른쪽"은 움직이고 있는 첫 손가락이 기준입니다.

**스크롤할 때는 두 손가락을 함께 대세요.** 한 손가락이 먼저 0.2초 넘게 닿아 있거나 움직인 뒤에 두 번째 손가락이 닿으면 클릭으로 처리됩니다.

## 설정

PC 트레이 아이콘을 **두 번 클릭**하면 설정 창이 열립니다. 폰 화면 방향, 포인터 감도, 스크롤 방향과 속도, 세 손가락 동작, 자동 실행을 바꿉니다. 폰 앱의 설정에는 "탭으로 클릭"과 등록 PC 관리가 있습니다.

## 알려진 제한

- 관리자 권한 창은 트레이의 **관리자로 다시 시작** 후에 조작됩니다. UAC 확인 화면은 조작할 수 없습니다.
- 세 손가락 동작은 단축키라서 손가락을 따라가는 애니메이션이 없습니다.
- PC 실행 파일은 서명되지 않아 SmartScreen 경고가 뜰 수 있습니다.

## 아직 실기기에서 확인하지 않은 것

- 앱 화면과 터치 조작 전체
- Wi-Fi 탐색과 USB 테더링 연결, 테더링 때 PC의 기본 인터넷 경로 (`Get-NetRoute -DestinationPrefix 0.0.0.0/0`)
- 왕복 시간 (설정 화면에 표시, 목표 20ms 이하)
- PC 트레이 메뉴, 페어링 창, 방화벽 규칙

## 빌드

```powershell
dotnet test windows/PhonePad.sln
dotnet publish windows/App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o build/windows
```

```powershell
$env:JAVA_HOME = "$env:USERPROFILE\dev-tools\jdk\jdk-21.0.13.1+2"; cd android; .\gradlew.bat :core:test :app:assembleDebug
```

Android SDK 위치는 `android/local.properties`의 `sdk.dir`에 적습니다.
