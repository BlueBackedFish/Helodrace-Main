# Helodrace

RimWorld 1.7용 종족 모드입니다. 산업 시대 변경에 사는 종족 헬로드와 서부 시대부터 현대까지의 무기·장비, 공장·유전·제철 설비, 전신과 무전으로 부르는 상단·대출·전진기지 지원을 추가합니다.

- 제작: BlueBackedFish, formingrain
- 라이선스: [MIT](LICENSE)

## 필요한 것

- RimWorld 1.7
- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)
- Biotech DLC
- Helod race - Blanca's Drugs

## 호환 모드

아래 모드를 켜면 호환 기능이 자동으로 적용됩니다.

- Facial Animation: 예전의 `Helodrace - Facial Animation` 모드는 함께 켜지 마세요.
- Gunplay (Forked): 예광탄에 붉은 궤적이 생깁니다.
- Show Me Your Hands

## 빌드

.NET 10 SDK가 필요합니다. 결과물은 `Assemblies/`에 만들어집니다.

```
dotnet build Source/Helodrace/Helodrace.csproj
```

RimWorld가 Steam 기본 위치에 없으면 `-p:RimWorldPath="설치 경로"`를 붙입니다.

## 작업할 때

작업 규칙과 커밋 제외 목록은 [AGENTS.md](AGENTS.md)에 있습니다. 아트 원본과 파이썬 도구는 저장소에 넣지 않습니다.
