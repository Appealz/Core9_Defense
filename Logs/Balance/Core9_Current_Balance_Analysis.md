# Core9 Defense 현행 밸런스 데이터 및 계산 로직 분석

- 분석 기준: 로컬 프로젝트 `F:\GitHub\Core9_Defense`
- 분석일: 2026-11-29
- 범위: Excel 7개, 실제 Unity ScriptableObject, `GameStartData`/Catalog, 런타임 C# 계산 및 보상·강화 경로
- 작업 방식: 읽기 전용 정적 분석. Excel, 운영 SO, 게임플레이 코드, 밸런스 값은 변경하지 않았다.
- 런타임 검증 제한: Unity Pipeline 서버가 연결되지 않아 Play Mode 시뮬레이션은 수행하지 못했다. 아래에서 “확정”은 직렬화 데이터와 C# 경로로 확정한 값이며, 실제 프레임·배치·충돌이 필요한 항목은 “플레이 검증 필요”로 표시한다.

## 0. 기준 자료와 런타임 우선순위

검사한 Excel은 정확히 다음 7개다.

1. `DataTables/Core_Table.xlsx`
2. `DataTables/Enemy_Table.xlsx`
3. `DataTables/GameConfig_Table.xlsx`
4. `DataTables/Gem_Table.xlsx`
5. `DataTables/Reward_Table.xlsx`
6. `DataTables/Tower_Table.xlsx`
7. `DataTables/Wave_Table.xlsx`

실제 시작 경로는 `Assets/Scenes/Battle.unity`의 `GameBootstrapper` → `Assets/Script/Game/GameStartData.asset` → Enemy/Tower/Reward/Balance Catalog다. 이번 범위의 Excel 값과 운영 SO 직렬화값을 비교한 결과, 타워·적·웨이브·보상·Gold 강화의 매핑된 필드는 일치했다. 따라서 아래 표의 “현재 적용값”은 SO 직렬화값을 기준으로 하며 Excel의 파일/시트/필드를 출처로 병기한다.

주의할 예외는 다음과 같다.

- C# 필드 선언 기본값과 SO 직렬화값이 여러 곳에서 다르다. Unity 런타임에서는 SO 값이 우선한다.
- `TowerCapacity`는 Excel에 있으나 실제 규칙은 `TowerCapacityPolicy.cs`에 하드코딩되어 있고 importer도 비교 전용으로 표시한다.
- `EnemyGoldGrowthRate`, `EnemyGoldGrowthStartWave`는 Excel 값이 비어 있고 런타임 매핑·사용처가 없다.
- `StartingTowerId`는 Excel과 SO가 모두 `Basic`이지만 현재 Excel Apply 경로는 시작 슬롯만 적용한다. 시작 타워 변경을 Excel에서 자동 반영하려면 importer 수정이 필요하다.

기존 밸런스 관련 자료로 `Assets/Tests/Editor/RewardBalanceDataTests.cs`도 확인했다. 이 테스트는 Reward asset 41개(새 타워 6, 글로벌 7, 코어 슬롯 7, 타입 18, Gold 3)의 등록 수와 일부 최종 값을 명시한다. 이번에는 Unity 연결 불가로 테스트를 실행하지 못했으므로, 테스트 소스와 실제 asset을 대조하는 근거로만 사용했다.

대표적인 “코드 기본값 ≠ 실제 SO” 사례:

| 항목 | 코드 기본값 | 실제 SO 적용값 |
|---|---:|---:|
| Wave 1~5 적 수 | 20, 21, 22, 25, 30 | 30, 32, 35, 40, 50 |
| Bomb 폭발 반경 | 2 | 6 |
| Laser 지속/폭 | 0.5초 / 0.3 | 1초 / 1 |
| Healer 정지 거리/회복 반경 | 3 / 3 | 7 / 5 |
| Player 레벨 초반 요구 EXP | 10, 15, 20, 25, 30 | 25, 35, 45, 55, 65 |
| 종료 Coins 기본값 | 30 | 0 |
| Reward 희귀도 기본 분포 | 47.619/30.952/16.667/4.762% | 70/18.307058/8.949523/2.743416% |

## A. 현행 밸런스 데이터

### A-1. 시작 및 타워 수 제한

출처: `GameConfig_Table.xlsx/GameSettings`, `GameConfig_Table.xlsx/TowerCapacity`, `TowerCatalog.asset`, `TowerCapacityPolicy.cs`.

- 시작 타워: Basic 1개
- 시작 슬롯: 5번. 이 값은 “타워 수 5개”가 아니라 3×3 코어의 슬롯 번호다.
- 최대 타워 수: Wave 1~4는 2, 이후 5웨이브마다 1씩 증가, 최대 9.

| 최대 타워 수 | 최초 가능 Wave |
|---:|---:|
| 1 | 1 (시작 상태) |
| 2 | 1 |
| 3 | 5 |
| 4 | 10 |
| 5 | 15 |
| 6 | 20 |
| 7 | 25 |
| 8 | 30 |
| 9 | 35 |

### A-2. 타워 기본 밸런스

출처: `Tower_Table.xlsx/Tower`, `Tower_Table.xlsx/TowerSpecialStats`, `Assets/Script/Tower/SO/*.asset`.

`AttackRate`는 이름과 달리 초당 공격 횟수가 아니라 **기본 공격 간격(초)** 이다. 표에는 혼동을 피하기 위해 간격과 환산 속도를 모두 적었다.

| 타워 | HP | 공격력 | 기본 간격 | 환산 공격속도 | 사거리 | 치명타 확률 | 치명타 배율 | 공격 특성 | 이론 DPS |
|---|---:|---:|---:|---:|---:|---:|---:|---|---:|
| Basic | 5 | 5 | 0.5초 | 2.0회/초 | 10 | 0% | ×2 | 단일 직선 투사체, 속도 20 | 10 |
| Rapid | 5 | 2 | 0.2초 | 5.0회/초 | 10 | 0% | ×2 | 단일 직선 투사체, 속도 20 | 10 |
| Burst | 2 | 2 | 1.0초 + 버스트 | 버스트 3발 | 10 | 0% | ×2 | 0.05초 간격 3발, 투사체 속도 10 | 약 5.45 |
| Bomb | 2 | 10 | 3.0초 | 0.333회/초 | 20 | 0% | ×2 | 유도 미사일, 충돌점 반경 6 폭발 | 대상당 3.33 |
| Laser | 3 | 10/틱 | 발사 간격 2.0초 | 0.5빔/초 | 필드값 12 | 0% | ×2 | 폭 1, 1초 지속, 0.1초마다 선형 관통 피해 | 대상당 약 50 |
| Area | 3 | 1 | 필드값 0 → 0.05초 clamp | 20회/초 | 5 | 0% | ×2 | 반경 내 모든 적에 즉시 Pulse | 대상당 20 |

이론 DPS 해석:

- Basic/Rapid: `공격력 ÷ 공격 간격`이다.
- Burst: 첫 발 즉시, 이후 0.05초 간격 두 번, 마지막 발 뒤 1초 cooldown이 시작된다. 명목 주기 약 `0.10 + 1.00 = 1.10초`, 따라서 `2×3/1.10 ≈ 5.45`. 프레임 양자화 때문에 실제 발사 시각에는 작은 차이가 난다.
- Bomb: 한 발이 폭발 반경 6 안의 모든 살아 있는 적에게 10을 준다. 표의 3.33은 **적 1개당** 값이며, 동시 피격 수만큼 총 유효 DPS가 증가한다.
- Laser: 빔이 유지되는 동안 약 0.1초마다 판정되어 명목상 1회 빔당 약 10틱이다. 같은 선형 박스에 들어온 모든 적을 관통한다. 실제 틱 수는 프레임 간격에 영향을 받을 수 있다. 또한 `LaserAttack`은 타워 사거리 12를 사용하지 않고 전투 영역 내 가장 가까운 적을 고르므로, 사거리 필드는 현재 타겟 획득 제한으로 동작하지 않는다.
- Area: 기본 `AttackRate=0`이 최소 공격 간격 0.05초로 clamp되어 초당 20 Pulse가 된다. 각 Pulse가 반경 5 내 모든 적을 공격한다.
- 모든 표기 DPS는 항상 사격 가능한 정지 표적을 가정한다. 투사체 이동·빗나감/충돌, 타겟 탐색, 적 밀도, 사거리, 빔 프레임 틱, 오버킬을 포함한 실제 DPS와 다르다.

치명타 기대 피해는 `AttackDamage × [1 + p × (CriticalMultiplier - 1)]`이다. 현재 기본 `p=0`이므로 기본 DPS에는 치명타가 반영되지 않는다. Burst는 발마다 별도 roll, Bomb은 미사일 한 발/폭발에 하나의 roll, Laser는 빔 생성 시 한 번 결정된 피해가 모든 틱에 적용된다.

런타임 투사체/특수값:

| 타워 | 세부 값 |
|---|---|
| Basic/Rapid | Projectile speed 20, lifetime 3초, collision radius 0.05 |
| Burst | Projectile speed 10, lifetime 3초, radius 0.05, 3발, shot interval 0.05초 |
| Bomb | Homing speed 7, lifetime 8초, collision radius 0.08, explosion radius 6 |
| Laser | Width 1, duration 1초, damage interval 0.1초, 전투 영역 끝까지 광선 |
| Area | Pulse radius는 현재 AttackRange 5, 투사체 없음 |

타워 타입 리워드 강화(`Tower_Table.xlsx/TowerTypeUpgrade`)도 실제 SO와 일치한다.

| 타워 | Lv1 | Lv2 | Lv3 |
|---|---|---|---|
| Basic | 공격력 +2 flat | 투사체 +1, spread 6 | 공격속도 +20% |
| Rapid | 공격력 +1 flat | 투사체 +1, spacing 0.35 | 사거리 +25% |
| Burst | 공격력 +1 flat | 버스트 발수 +1 | 사거리 +25% |
| Bomb | 공격력 +3 flat | 공격속도 +15% | 공격속도 +15% |
| Laser | 공격력 +3 flat | 폭 +0.5 | 공격속도 +20% |
| Area | 공격력 +1 flat | 사거리 +25% | 공격력 +1 flat |

### A-3. 적 기본 밸런스

출처: `Enemy_Table.xlsx/Enemy`, `Enemy_Table.xlsx/EnemySpecialStats`, `Assets/Script/Enemy/SO/*.asset`.

| 적 | HP | 공격력 | 공격 주기 | 이동속도 | Gold | EXP | 최초 Wave | 특성 |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| Normal | 10 | 1 | 1초 필드 | 3 | 3 | 1 | 1 | 근접. 코어 경계 접촉 시 피격 우선 타워를 1회 공격 후 제거 |
| Ranged | 5 | 1 | 1초 | 2 | 3 | 2 | 4 | 거리 5에서 정지, 즉시 첫 탄 후 1초마다 발사. 탄속 5, 수명 5초 |
| Tank | 20 | 2 | 0초 필드 | 1 | 5 | 1 | 7 | 근접. 접촉 1회 공격 후 제거 |
| Split | 2 | 1 | 0초 필드 | 2 | 0 | 2 | 9 | **처치되었을 때만** Split-mini 2개 생성 |
| Healer | 5 | 0 | 0초 필드 | 2 | 5 | 3 | 4 | Support, 전투 적 회복 및 후퇴 로직 |
| Split-mini | 3 | 1 | 1초 필드 | 3 | 3 | 0 | 동적(첫 가능 9) | Split의 자식. 근접 1회 공격 후 제거 |

근접형의 `AttackCooldown`은 현재 접촉 후 적 자체가 제거되므로 반복 공격에 사용되지 않는다. Ranged만 cooldown을 반복 발사에 사용한다.

특수 능력:

- Split: 부모가 `Killed` 원인으로 죽을 때 2개를 생성한다. 부모가 코어에 도달하면 분열하지 않는다. 자식은 부모와 같은 웨이브 HP/공격력 배율을 받는다. 부모 Gold 0, 자식은 각각 3이므로 부모와 두 자식을 모두 처치할 때 계획된 Split 1개당 실질 Gold는 6이다.
- Healer: 코어와 거리 7에서 정지하고, 활성화 즉시 및 매 2초마다 반경 5의 다른 회복 가능 적을 1 HP 회복한다. 자신과 다른 Healer는 회복할 수 없다. Combat 적과 pending split spawn이 모두 없어지면 피격 없이 5초 대기 후 속도 8로 화면 밖 후퇴한다. 후퇴는 kill이 아니므로 Gold/EXP가 없다.
- Ranged: 사거리 5 안에서 코어의 피격 우선 타워를 공격한다. 첫 공격은 cooldown 대기 없이 시작한다.
- 코어 피해는 별도 코어 HP에 들어가지 않는다. `CoreBoard`의 피격 우선순위 `9,7,3,1,8,6,4,2,5`에서 첫 점유 타워가 피해를 받는다. 시작 타워 하나만 슬롯 5에 있을 때는 그 Basic이 모든 코어 피해를 받는다.

### A-4. 웨이브 성장 공식과 Wave 1~35

출처: `Wave_Table.xlsx/WaveEnemies`, `WaveRules`, `WavePatterns`, `WaveSettings`, `WaveGenerationSettings.asset`, `WaveDifficultyCalculator.cs`, `WavePlanGenerator.cs`.

| Wave | 적 수 | HP 배율 | 공격 배율 | Spawn 간격(초) | 첫~마지막 Spawn(초) | 등장 가능 적 |
|---:|---:|---:|---:|---:|---:|---|
| 1 | 30 | 1.000000 | 1.000000 | 0.789474 | 22.895 | N |
| 2 | 32 | 1.100000 | 1.000000 | 0.757895 | 23.495 | N |
| 3 | 35 | 1.210000 | 1.070000 | 0.727579 | 24.738 | N |
| 4 | 40 | 1.331000 | 1.070000 | 0.698476 | 27.241 | N/R/H |
| 5 | 50 | 1.464100 | 1.144900 | 0.670537 | 32.856 | N/R |
| 6 | 51 | 1.610510 | 1.144900 | 0.643715 | 32.186 | N/R |
| 7 | 52 | 1.771561 | 1.225043 | 0.617967 | 31.516 | N/R/T |
| 8 | 54 | 1.948717 | 1.225043 | 0.593248 | 31.442 | N/R/T/H |
| 9 | 57 | 2.143589 | 1.310796 | 0.569518 | 31.893 | N/R/T/S/H |
| 10 | 60 | 2.357948 | 1.310796 | 0.546737 | 32.258 | N/R/T/S/H |
| 11 | 61 | 2.593742 | 1.402552 | 0.524868 | 31.492 | N/R/T/S/H |
| 12 | 62 | 2.853117 | 1.402552 | 0.503873 | 30.736 | N/R/T/S/H |
| 13 | 64 | 3.138428 | 1.500730 | 0.483718 | 30.474 | N/R/T/S/H |
| 14 | 67 | 3.452271 | 1.500730 | 0.464370 | 30.648 | N/R/T/S/H |
| 15 | 70 | 3.797498 | 1.605781 | 0.445795 | 30.760 | N/R/T/S/H |
| 16 | 71 | 4.177248 | 1.605781 | 0.427963 | 29.957 | N/R/T/S/H |
| 17 | 72 | 4.594973 | 1.718186 | 0.410844 | 29.170 | N/R/T/S/H |
| 18 | 74 | 5.054470 | 1.718186 | 0.394411 | 28.792 | N/R/T/S/H |
| 19 | 77 | 5.559917 | 1.838459 | 0.378634 | 28.776 | N/R/T/S/H |
| 20 | 80 | 6.115909 | 1.838459 | 0.363489 | 28.716 | N/R/T/S/H |
| 21 | 81 | 6.727500 | 1.967151 | 0.350000 | 28.000 | N/R/T/S/H |
| 22 | 82 | 7.400250 | 1.967151 | 0.350000 | 28.350 | N/R/T/S/H |
| 23 | 84 | 8.140275 | 2.104852 | 0.350000 | 29.050 | N/R/T/S/H |
| 24 | 87 | 8.954302 | 2.104852 | 0.350000 | 30.100 | N/R/T/S/H |
| 25 | 90 | 9.849733 | 2.252192 | 0.350000 | 31.150 | N/R/T/S/H |
| 26 | 91 | 10.834706 | 2.252192 | 0.350000 | 31.500 | N/R/T/S/H |
| 27 | 92 | 11.918177 | 2.409845 | 0.350000 | 31.850 | N/R/T/S/H |
| 28 | 94 | 13.109994 | 2.409845 | 0.350000 | 32.550 | N/R/T/S/H |
| 29 | 97 | 14.420994 | 2.578534 | 0.350000 | 33.600 | N/R/T/S/H |
| 30 | 100 | 15.863093 | 2.578534 | 0.350000 | 34.650 | N/R/T/S/H |
| 31 | 101 | 17.449402 | 2.759032 | 0.350000 | 35.000 | N/R/T/S/H |
| 32 | 102 | 19.194342 | 2.759032 | 0.350000 | 35.350 | N/R/T/S/H |
| 33 | 104 | 21.113777 | 2.952164 | 0.350000 | 36.050 | N/R/T/S/H |
| 34 | 107 | 23.225154 | 2.952164 | 0.350000 | 37.100 | N/R/T/S/H |
| 35 | 110 | 25.547670 | 3.158815 | 0.350000 | 38.150 | N/R/T/S/H |

약어: N=Normal, R=Ranged, T=Tank, S=Split, H=Healer. Split-mini는 계획 적이 아니라 Split 처치 후 동적으로 추가된다.

패턴 가중치(모두 선택 가중치 1):

| 패턴 | Normal | Ranged | Tank | Split | Healer |
|---|---:|---:|---:|---:|---:|
| Balanced | 55 | 20 | 15 | 7 | 3 |
| RangedPressure | 50 | 40 | 0 | 0 | 10 |
| TankFrontline | 55 | 10 | 30 | 0 | 5 |
| SplitSwarm | 60 | 10 | 0 | 25 | 5 |
| Sustain | 55 | 20 | 15 | 0 | 10 |

- Wave 1~3은 `NormalOnly`로 강제된다.
- 이후에는 현재 등장 가능한 적만 요구하는 패턴 중 하나를 가중 선택한다. 현재 모든 패턴 가중치가 1이므로 eligible 패턴끼리는 균등하다.
- `WaveEnemies/FirstWaveMinimumCount`는 Normal W1, Ranged W4, Tank W7, Split W9, Healer W4의 각 최초 등장 Wave에 최소 1개를 보장한다. 최대 수는 모두 0으로, 런타임에서는 무제한 의미다.
- Healer는 `WaveRules`에 의해 Wave 5~7에서 제외되고, Wave 8 이후에는 별도 `MinimumCountRules`로 최소 1개가 보장된다.
- 같은 적 연속 Spawn 상한은 2다. 이는 순서를 제약하지만 최종 구성 수는 바꾸지 않는다.
- fixed seed는 false다. SO의 seed 9709는 현 설정에서 사용되지 않고 런 시작 시 seed가 생성된다.
- Wave 종료는 기본 spawn plan 완료, pending Split spawn 0, 살아 있는 적 0을 모두 만족해야 한다. 전투형 적이 사라진 뒤 Healer가 남으면 후퇴 대기/이동까지 종료를 지연할 수 있다.
- 표의 Spawn 시간은 `(적 수-1)×간격`, 즉 첫 spawn부터 마지막 기본 spawn까지다. 마지막 적 처치, 분열 자식, Healer 후퇴, Reward/재배치 UI는 포함하지 않는다.

## B. 주요 계산 공식

### B-1. 적 수

Wave 1~5는 SO 배열 `30, 32, 35, 40, 50`을 그대로 사용한다.

Wave `w > 5`에서:

```text
offset = w - 5
completedSegments = floor((offset - 1) / 5)
position = ((offset - 1) mod 5) + 1
count = 50 + completedSegments × 10 + ceil(10 × (position / 5)^2)
```

구현: `Assets/Script/Wave/WaveDifficultyCalculator.cs`; 데이터: `Wave_Table.xlsx/WaveSettings`의 `WaveInitialCount/Wave1..5`, `WavesPerGrowthSegment=5`, `EnemyIncreasePerSegment=10`, `GrowthCurveExponent=2`.

### B-2. 적 HP와 공격력

```text
HP(w) = BaseHP × 1.10^(w-1)
Damage(w) = BaseDamage × 1.07^floor((w-1)/2)
```

부동소수점 그대로 사용하며 정수 반올림하지 않는다. 구현: `Assets/Script/Enemy/EnemyFactory.cs`; 데이터: `Wave_Table.xlsx/WaveSettings`의 `HpMultiplierPerWave`, `WavesPerDamageIncrease`, `DamageMultiplierPerStep`.

최초 등장 실제 예:

| 적 | Wave | 실제 HP | 실제 공격력 |
|---|---:|---:|---:|
| Normal | 1 | 10.000000 | 1.000000 |
| Ranged | 4 | 6.655000 | 1.070000 |
| Tank | 7 | 35.431220 | 2.450086 |
| Split | 9 | 4.287178 | 1.310796 |
| Healer | 4 | 6.655000 | 0 |
| Split-mini | 9 자식 | 6.430767 | 1.310796 |

### B-3. Spawn 간격

```text
baseInterval = 15 / (20 - 1) = 0.7894736842초
interval(w) = max(0.35, baseInterval × 0.96^(w-1))
spawnDuration(w) = (plannedCount(w)-1) × interval(w)
```

Wave 21부터 최소 간격 0.35초에 걸린다. 구현: `WavePlanGenerator.cs`; 데이터: `Wave_Table.xlsx/WaveSettings`의 `ReferenceEnemyCount`, `ReferenceSpawnDuration`, `SpawnIntervalMultiplierPerWave`, `MinimumSpawnInterval`.

### B-4. 타워 스탯 및 공격 간격

모든 소스의 flat과 percent를 각각 합산한 후:

```text
FinalStat = (BaseStat + ΣFlat) × (1 + ΣPercent)
BaseAttackSpeed = 1 / max(MinAttackInterval, AttackRate)
FinalAttackInterval = max(MinAttackInterval, 1 / FinalAttackSpeed)
```

소스 합산 순서는 수학적으로 하나의 합이며 global, core Gold, slot, type, individual Gold가 들어간다. 구현: `TowerStats.cs:99-148`, `TowerStatModifiers.cs:106-125`.

Clamp:

- Damage ≥ 0
- MaxHP ≥ 1
- AttackSpeed ≥ 0.01
- CriticalChance는 `[0, CriticalChanceCap]`
- Range ≥ 0
- CriticalDamage ≥ 1
- 타워가 살아 있는 상태에서 MaxHP가 증가하면 현재 HP도 같은 delta만큼 증가한다.

### B-5. Gold 지급

```text
KillGold = EnemyConfig.GoldReward
WaveGold = 처치된 각 Enemy의 KillGold 합
```

`EnemyKilled` 이벤트에서 `EnemyGoldRewardService`가 정수 `AddGold`를 호출한다. 소수/반올림 단계는 없고 int overflow는 최대값으로 포화한다. Wave clear 자체 보상은 없다.

- Split 부모: 0
- Split-mini: 각 3
- 코어 도달 적: kill이 아니므로 0
- 후퇴 Healer: kill이 아니므로 0
- Reward Gold 카드: Bronze 100, Silver 200, Gold 400이며 선택 즉시 추가. 웨이브 확정 수익은 아니다.
- 게임 종료 `Coins = 0 + 10×도달 Wave`는 Gold와 다른 재화다.
- Flying Gem도 Gold가 아니라 영구 `GemsWallet` 재화다. 현재 5~10초 간격, 최대 1개, 수집당 1~3 Gems이므로 Wave Gold 표에 포함하지 않았다. 출처: `Gem_Table.xlsx/GemSettings`, `FlyingGemSettings.asset`.
- `EnemyGoldGrowthRate`, `EnemyGoldGrowthStartWave`: Excel 공란, validator가 “미결정/런타임 매핑 없음”으로 취급. 실제 계산·사용처 없음.

### B-6. Gold 강화 비용

현재 모든 Gold 강화는 Linear다. 현재 레벨을 `L`(첫 구매 전 0)이라 하면:

```text
NextCost(L) = ceil(BaseCost + CostGrowthValue × L)
CumulativeCost(n) = n×BaseCost + CostGrowthValue×n×(n-1)/2
TotalFlatIncrease(n) = IncreasePerLevel × n
```

현재 BaseCost/Growth가 정수이므로 ceil이 결과를 바꾸지는 않는다. 구현: `GoldUpgradeCostUtility.cs`, `CoreGoldUpgradeData.cs`, `TowerGoldUpgradeData.cs`.

## C. Gold 경제 분석

### C-1. Wave 1~35 처치 Gold

표의 조건:

- 기본 계획 적, 처치로 생성된 Split-mini까지 모두 처치한다.
- 무작위 패턴과 정수 remainder 배분을 실제 생성 규칙에 맞춰 열거한 최소/기대/최대다.
- 코어 도달, Healer 후퇴가 발생하면 실제 Gold는 표보다 감소한다.
- Reward Gold 카드는 선택 의존이므로 “기타 확정 Gold”에서 제외한다. 현재 기타 확정 Gold는 전 Wave 0이다.
- “누적”은 Gold를 전혀 소비하지 않는 조건이다.

| Wave | 처치 Gold 최소 | 기대 | 최대 | 기타 확정 | 누적 최소 | 누적 기대 | 누적 최대 |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 90 | 90.000 | 90 | 0 | 90 | 90.000 | 90 |
| 2 | 96 | 96.000 | 96 | 0 | 186 | 186.000 | 186 |
| 3 | 105 | 105.000 | 105 | 0 | 291 | 291.000 | 291 |
| 4 | 124 | 128.281 | 134 | 0 | 415 | 419.281 | 425 |
| 5 | 150 | 150.000 | 150 | 0 | 565 | 569.281 | 575 |
| 6 | 153 | 153.000 | 153 | 0 | 718 | 722.281 | 728 |
| 7 | 158 | 174.404 | 192 | 0 | 876 | 896.685 | 920 |
| 8 | 174 | 187.061 | 202 | 0 | 1050 | 1083.746 | 1122 |
| 9 | 186 | 206.384 | 225 | 0 | 1236 | 1290.130 | 1347 |
| 10 | 192 | 214.240 | 234 | 0 | 1428 | 1504.370 | 1581 |
| 11 | 197 | 218.840 | 236 | 0 | 1625 | 1723.210 | 1817 |
| 12 | 200 | 222.241 | 242 | 0 | 1825 | 1945.451 | 2059 |
| 13 | 206 | 229.034 | 251 | 0 | 2031 | 2174.485 | 2310 |
| 14 | 215 | 239.383 | 263 | 0 | 2246 | 2413.868 | 2573 |
| 15 | 224 | 250.405 | 275 | 0 | 2470 | 2664.273 | 2848 |
| 16 | 229 | 254.204 | 275 | 0 | 2699 | 2918.477 | 3123 |
| 17 | 232 | 257.546 | 281 | 0 | 2931 | 3176.023 | 3404 |
| 18 | 238 | 264.670 | 290 | 0 | 3169 | 3440.693 | 3694 |
| 19 | 247 | 275.509 | 301 | 0 | 3416 | 3716.202 | 3995 |
| 20 | 256 | 285.467 | 311 | 0 | 3672 | 4001.669 | 4306 |
| 21 | 261 | 290.120 | 313 | 0 | 3933 | 4291.789 | 4619 |
| 22 | 264 | 293.481 | 319 | 0 | 4197 | 4585.270 | 4938 |
| 23 | 270 | 300.260 | 328 | 0 | 4467 | 4885.530 | 5266 |
| 24 | 279 | 310.996 | 340 | 0 | 4746 | 5196.526 | 5606 |
| 25 | 288 | 321.765 | 352 | 0 | 5034 | 5518.291 | 5958 |
| 26 | 293 | 325.544 | 352 | 0 | 5327 | 5843.835 | 6310 |
| 27 | 296 | 328.886 | 358 | 0 | 5623 | 6172.721 | 6668 |
| 28 | 302 | 335.657 | 367 | 0 | 5925 | 6508.378 | 7035 |
| 29 | 311 | 346.506 | 378 | 0 | 6236 | 6854.884 | 7413 |
| 30 | 320 | 356.376 | 388 | 0 | 6556 | 7211.260 | 7801 |
| 31 | 325 | 361.400 | 390 | 0 | 6881 | 7572.660 | 8191 |
| 32 | 328 | 364.964 | 396 | 0 | 7209 | 7937.624 | 8587 |
| 33 | 334 | 371.830 | 405 | 0 | 7543 | 8309.454 | 8992 |
| 34 | 343 | 382.236 | 417 | 0 | 7886 | 8691.690 | 9409 |
| 35 | 352 | 392.992 | 429 | 0 | 8238 | 9084.682 | 9838 |

상세 기대 적 구성과 분열 후 처리 개체 수는 `wave_1_35.csv`에 있다. 예를 들어 Wave 9는 계획 57개지만 full-kill 조건에서 Split 자식까지 포함한 처리 개체가 최소 59, 기대 65.848, 최대 89다.

### C-2. 개별 타워 Gold 강화

출처: `Tower_Table.xlsx/TowerGoldUpgrade`, `Assets/Script/Gold/SO/TowerGoldUpgrade/*.asset`.

| 강화 | 1레벨 증가 | BaseCost | 레벨당 비용 증가 | 최대 레벨 |
|---|---:|---:|---:|---|
| AttackDamage | +1 flat | 50 | +25 | 제한 없음 |
| AttackSpeed | +0.05 flat | 75 | +35 | 제한 없음 |
| MaxHP | +10 flat | 50 | +25 | 제한 없음 |

SO에는 `MaxLevel=1`이 직렬화되어 있으나 `HasMaxLevel=false`이므로 실제로는 무시된다. 타워 종류별 비용 차이는 없다.

### C-3. 코어 전체 Gold 강화

출처: `Core_Table.xlsx/CoreGoldUpgrade`, `Assets/Script/Gold/SO/CoreGoldUpgrade/*.asset`.

| 강화 | 1레벨 증가 | BaseCost | 레벨당 비용 증가 | 최대 레벨 |
|---|---:|---:|---:|---|
| AttackDamage | 모든 타워 +1 flat | 50 | +25 | 제한 없음 |
| AttackSpeed | 모든 타워 +0.05 flat | 75 | +35 | 제한 없음 |
| CriticalChance | 모든 타워 +0.01 | 100 | +50 | 제한 없음 |
| CriticalDamage | 모든 타워 +0.1 | 100 | +50 | 제한 없음 |
| MaxHP | 모든 타워 +10 flat | 50 | +25 | 제한 없음 |

기존 타워는 구매 직후 refresh되고, 이후 새로 설치되는 타워도 공유 core modifier를 받아 동일 효과를 얻는다. 타워가 파괴되어도 core modifier는 유지된다.

### C-4. 강화 레벨 1~20 비용

동일 비용 계열은 한 표로 묶었다. 누적 증가량은 각 강화의 “1레벨 증가량 × 레벨”이다.

| Lv | 50/+25 계열 필요/누적 | 75/+35 계열 필요/누적 | 100/+50 계열 필요/누적 |
|---:|---:|---:|---:|
| 1 | 50 / 50 | 75 / 75 | 100 / 100 |
| 2 | 75 / 125 | 110 / 185 | 150 / 250 |
| 3 | 100 / 225 | 145 / 330 | 200 / 450 |
| 4 | 125 / 350 | 180 / 510 | 250 / 700 |
| 5 | 150 / 500 | 215 / 725 | 300 / 1000 |
| 6 | 175 / 675 | 250 / 975 | 350 / 1350 |
| 7 | 200 / 875 | 285 / 1260 | 400 / 1750 |
| 8 | 225 / 1100 | 320 / 1580 | 450 / 2200 |
| 9 | 250 / 1350 | 355 / 1935 | 500 / 2700 |
| 10 | 275 / 1625 | 390 / 2325 | 550 / 3250 |
| 11 | 300 / 1925 | 425 / 2750 | 600 / 3850 |
| 12 | 325 / 2250 | 460 / 3210 | 650 / 4500 |
| 13 | 350 / 2600 | 495 / 3705 | 700 / 5200 |
| 14 | 375 / 2975 | 530 / 4235 | 750 / 5950 |
| 15 | 400 / 3375 | 565 / 4800 | 800 / 6750 |
| 16 | 425 / 3800 | 600 / 5400 | 850 / 7600 |
| 17 | 450 / 4250 | 635 / 6035 | 900 / 8500 |
| 18 | 475 / 4725 | 670 / 6705 | 950 / 9450 |
| 19 | 500 / 5225 | 705 / 7410 | 1000 / 10450 |
| 20 | 525 / 5750 | 740 / 8150 | 1050 / 11500 |

- 50/+25 계열: core/individual Damage, core/individual MaxHP.
- 75/+35 계열: core/individual AttackSpeed.
- 100/+50 계열: core CriticalChance, core CriticalDamage.
- 상세 누적 스탯량은 `gold_upgrade_levels_1_20.csv`에 포함했다.

구매는 `GameState.Playing`에서만 가능하다. RewardSelection이나 재배치 중에는 살 수 없다.

### C-5. 개별 강화와 전체 강화 효율

비교 가정:

- 동일 스탯, 동일 타입의 타워들을 비교한다.
- reward/type/slot percent modifier는 0으로 두고 raw flat 증가량을 비교한다.
- 현재 공통 세 스탯(Damage/Speed/HP)은 core와 individual의 1레벨 증가량과 비용 곡선이 완전히 동일하다.
- 실제 final 증가량은 타워별 percent 보너스가 있으면 `flat 증가 × (1+해당 percent 합)`이며, AttackSpeed의 DPS 환산은 공격 모드에 따라 비선형이다.

결론: **현재 역전점은 6~7개가 아니다. 1개에서는 동일하고, 2개부터 전체 강화가 즉시 우세하다.**

동일 레벨의 동일 능력치를 모든 타워에 주는 비용은:

```text
Core 비용 = C(level)
Individual 비용 = 타워 수 N × C(level)
Individual/Core 비용비 = N
```

| 타워 수 | 최초 수용 가능 Wave | Core 1회 Gold | Core 총 flat 효과 | Individual 동일 Gold의 총 flat | 모든 타워 동일 +1의 개별/Core 비용비 |
|---:|---:|---:|---:|---:|---:|
| 1 | 1 | 50 | 1 | 1 | 1× |
| 2 | 1 | 50 | 2 | 1 | 2× |
| 3 | 5 | 50 | 3 | 1 | 3× |
| 5 | 15 | 50 | 5 | 1 | 5× |
| 6 | 20 | 50 | 6 | 1 | 6× |
| 7 | 25 | 50 | 7 | 1 | 7× |
| 9 | 35 | 50 | 9 | 1 | 9× |

AttackDamage의 더 높은 투자 예:

| 타워 수 | Core Lv5, 500G 총 flat | 동일 500G의 개별 최적 분배 | Core Lv20, 5750G 총 flat | 동일 5750G의 개별 최적 분배 |
|---:|---:|---:|---:|---:|
| 1 | 5 | 5 | 20 | 20 |
| 2 | 10 | 6 | 40 | 27 |
| 3 | 15 | 7 | 60 | 32 |
| 5 | 25 | 8 | 100 | 41 |
| 6 | 30 | 8 | 120 | 44 |
| 7 | 35 | 9 | 140 | 47 |
| 9 | 45 | 9 | 180 | 52 |

동일 Gold에서 개별 강화는 낮은 레벨을 여러 타워에 분산하는 것이 선형 비용 증가 때문에 최적이다. 모든 레벨·스탯·타워 수에 대한 분배는 `upgrade_efficiency_by_tower_count.csv`에 있다.

파괴 차이:

- Core 강화: 남은 타워와 미래 타워에 계속 유지된다.
- Individual 강화: 해당 타워가 파괴되면 일반적으로 그 투자 효과와 레벨 상태가 함께 사라진다.
- Continue 복구 경로는 마지막 파괴 타워의 individual modifier snapshot을 복원하지만 `TowerGoldUpgradeManager`의 레벨 dictionary는 복원하지 않는다. 따라서 효과는 남아 있는데 UI/다음 비용 레벨은 0부터 다시 보일 수 있는 상태 불일치가 코드상 존재한다. 실제 Continue 동작 검증이 필요하다.

## D. 현재 밸런스와 목표 간 차이

### D-1. 초반 경제와 전투력

확정 가능한 수치:

- Wave 1은 Normal 30개, 처치 Gold 90, 총 HP 300이다.
- Basic은 기본 10 DPS이며 Normal 1개(HP 10)를 2발에 처치한다.
- 60발이 필요하고, 항상 타겟이 있다면 첫 발 즉시 기준 마지막 발 emission은 약 29.5초다. Wave 1 기본 spawn window는 22.895초다.
- Normal 유입 체력률은 spawn 구간 평균 약 `10/0.789474 = 12.67 HP/s`로 Basic 10 DPS보다 높다. 따라서 spawn 중 backlog가 생기는 방향이다.
- Wave 2 Normal HP는 11이므로 Basic은 3발이 필요하다. 32개의 총 HP는 352, 순수 연속 사격 작업량은 35.2초다. Wave 2 spawn window는 23.495초다.
- Basic HP 5, Wave 1 Normal 공격력 1이므로 시작 Basic은 코어에 도달한 Normal 5회의 피해로 파괴된다.

그러나 Wave 1 클리어/2웨이브 내 게임오버는 확정할 수 없다. 적 spawn 위치에서 코어까지의 이동거리와 각도, Basic 사거리 진입 시점, 투사체 비행·충돌, 타겟 교체, 실제 프레임, 플레이어 리워드/배치가 필요하다. 현재 수치는 “초반 압박이 존재한다”는 방향성만 보여 준다.

첫 구매 시점:

- Wave 1 Normal은 3 Gold씩 준다.
- Damage/HP 개별 또는 전체 강화 50G: 17번째 처치 후 51G에서 가능.
- Speed 개별 또는 전체 강화 75G: 25번째 처치 후 정확히 75G에서 가능.
- Core Crit 계열 100G: Wave 1 처치 Gold 90만으로는 불가능.
- 구매를 Wave 종료 뒤로 미루면 RewardSelection 상태에서는 구매할 수 없으므로 다음 `Playing` 상태인 Wave 2에서 가능하다.
- Wave 1 EXP는 30이고 첫 레벨 요구 EXP는 25이므로, 전부 처치하면 첫 Reward 선택 1회가 발생한다. Gold 카드가 후보/자동 선택되는 것은 확정이 아니다.

Wave 1~5 체급:

| Wave | 적 수 | HP 배율 | 공격 배율 | Normal HP | Normal 공격력 |
|---:|---:|---:|---:|---:|---:|
| 1 | 30 | 1.0000 | 1.0000 | 10.000 | 1.0000 |
| 2 | 32 | 1.1000 | 1.0000 | 11.000 | 1.0000 |
| 3 | 35 | 1.2100 | 1.0700 | 12.100 | 1.0700 |
| 4 | 40 | 1.3310 | 1.0700 | 13.310 | 1.0700 |
| 5 | 50 | 1.4641 | 1.1449 | 14.641 | 1.1449 |

### D-2. 목표 대비 확인된 차이

| 목표 | 현행 판단 |
|---|---|
| Basic 1개 시작 | 충족. `StartingTower=Basic`, 슬롯 5 |
| 첫 Wave 기본 타워 클리어 가능 | 정적 수치만으로 미확정. Basic 처리율이 spawn 중 HP 유입률보다 낮아 backlog가 생기므로 플레이 검증 우선순위가 높음 |
| Wave 1 Gold로 초기 강화 1회 | 수익 총액 90으로 충족 가능. 전투 중 17번째 kill부터 50G 강화 가능 |
| 미개입 시 2웨이브 내 게임오버 | 미확정. Wave 2부터 3발/Normal이고 처리 요구가 증가하지만 실제 이동·피격 시뮬레이션 필요 |
| 적극 개입 시 더 높은 Wave | 시스템상 강화/Reward가 존재하나 생존 개선 폭은 플레이 검증 필요 |
| 6~7타워에서 전체 강화 매력 상승 | 불충족. 현재는 1타워 동일, 2타워부터 전체 강화가 이미 더 효율적 |
| 2배속 7~10분 | 실제 플레이타임 미확정 |

2배속 기준 **spawn만** 누적한 하한적 참고치:

| 도달 Wave | 누적 기본 spawn 시간(1×) | 2× 환산 |
|---:|---:|---:|
| 5 | 131.224초 | 1.094분 |
| 10 | 290.519초 | 2.421분 |
| 15 | 444.630초 | 3.705분 |
| 20 | 590.041초 | 4.917분 |
| 25 | 736.691초 | 6.139분 |
| 30 | 900.841초 | 7.507분 |
| 35 | 1082.491초 | 9.021분 |

이는 실제 플레이타임이 아니다. 마지막 spawn 후 전투, Split, Healer 후퇴, 타겟 공백, RewardSelection 기본 30초(unscaled), 재배치 대기 기본 30초(unscaled), 입력 시간이 추가된다. 따라서 7~10분 목표는 타임라인 계측 플레이가 필요하다.

### D-3. 현재 경제 구조의 특징

1. 기본 kill Gold는 웨이브가 올라가도 직접 증가하지 않는다. 수익 증가는 적 수와 비싼 적 구성 변화에만 의존한다.
2. 적 HP는 매 Wave 10% 복리, 공격력은 2 Wave마다 7% 복리인 반면 Gold/적은 고정이다. 결과적으로 동일 Gold 1을 얻기 위한 요구 피해량은 Wave에 따라 빠르게 증가한다.
3. Split은 부모 Gold 0이지만 성공적으로 부모와 자식을 모두 처치하면 6 Gold다. 코어 도달 시 분열도 수익도 없으므로 실수/화력 부족의 Gold 손실이 다른 적보다 크다.
4. Healer는 처치 시 5 Gold지만 후퇴하면 0이다. Wave 종료 직전 처리 방식이 수익 편차를 만든다.
5. Core와 Individual의 공통 강화 곡선이 같아, Core가 미래 타워 적용·파괴 내성까지 포함해 구조적으로 압도적이다.
6. 개별 강화의 유일한 경제적 장점은 필요한 단일 타워에만 집중할 수 있다는 점이지만, 1타워일 때조차 비용 우위는 없고 동일하다.

## E. 1차 밸런싱 조정 후보

이 절은 변경 후보의 우선순위만 제시하며 신규 수치를 확정하지 않는다.

1. **개별/전체 Gold 강화 비용 곡선 분리**
   - 현재 공통 스탯의 증가량·비용이 같아 2타워부터 Core가 즉시 우세하다.
   - 목표가 6~7타워 부근 역전이라면 Core의 base/growth/increase와 Individual 곡선을 별도로 조정해 crossover를 다시 계산해야 한다.
   - 신규 타워까지 소급 적용되고 파괴에도 유지되는 Core의 옵션 가치도 단순 총 스탯보다 높게 평가해야 한다.

2. **초반 Basic 처리율과 Wave 1 spawn 압력 검증**
   - Basic 10 DPS 대 Wave 1 spawn HP 유입 12.67 HP/s다.
   - Basic Damage/interval, Normal HP/move speed, Wave 1 count/interval 중 어느 축을 조정할지는 실제 Wave 1 타임라인 계측 후 결정하는 것이 안전하다.

3. **Wave 2~5의 체급 계단**
   - Wave 2에서 Normal 처치 발수가 2→3으로 증가하고 Wave 5에서 적 수가 40→50으로 뛴다.
   - 초기 실패 목표와 리워드 개입 효과를 함께 보려면 kill/코어 도달/타워 HP 타임라인을 수집해야 한다.

4. **Gold 실질 가치 감소 곡선**
   - 적 HP는 복리 증가하지만 적 Gold는 고정이고 미구현 성장 설정은 비어 있다.
   - Enemy base Gold, 구성 가중치, 강화 비용, 혹은 실제 Gold 성장 구현 중 어느 방식을 채택할지 설계 결정이 필요하다.

5. **AoE 타워의 단일 DPS 표기 분리**
   - Area/Laser/Bomb은 동시 타격 수에 따라 실질 DPS가 배수로 증가한다.
   - 1차 밸런싱에서는 단일 대상 DPS와 기준 적 밀도에서의 유효 DPS를 별도 지표로 관리해야 한다.

6. **Laser 사거리 필드의 의미 정리**
   - 현재 Laser는 `AttackRange=12`를 무시하고 combat bounds 전체에서 타겟을 찾는다.
   - 의도라면 데이터 설명을 수정하고, 의도가 아니라면 코드 타겟 정책을 수정해야 한다.

7. **Continue 후 개별 강화 레벨 복원 일관성**
   - modifier와 구매 레벨/비용 상태가 함께 복구되는지 런타임 검증하고 불일치가 재현되면 수정해야 한다.

## F. 추가 구현 필요 사항

### F-1. 현재 Excel/SO 데이터 변경만으로 조정 가능한 항목

- 타워 기본 HP, 공격력, AttackRate, 사거리, 치명타, 투사체/폭발/빔/버스트 특수값
- 적 기본 HP, 공격력, 이동속도, 사거리/cooldown, Gold/EXP, 특수 능력 수치
- Wave 1~5 적 수, 이후 증가 segment/increase/exponent, HP/공격 성장 배율, spawn interval/floor
- 적 최초 등장/제외 Wave, 최소/최대 수, 패턴 구성비/가중치
- 개별 및 Core Gold 강화의 flat 증가, base cost, linear growth, max-level flag
- Reward 확률, Gold 카드 금액, 타워/글로벌/슬롯 효과
- 단, “Excel 변경 → Apply” 지원 필드에 한한다. 직접 운영 SO를 바꾸는 것과 Excel importer 지원 여부는 별개다.

### F-2. C# 수정이 필요한 항목

- `EnemyGoldGrowthRate`, `EnemyGoldGrowthStartWave`를 실제 Gold 계산에 도입
- Wave clear Gold 또는 기타 확정 Gold 지급 추가
- Gold를 소수/배율 기반으로 계산하고 별도 반올림 규칙 적용
- `TowerCapacity`를 Excel에서 런타임 정책으로 적용하도록 변경
- `StartingTowerId`를 Excel Apply 경로에 포함
- 구매를 RewardSelection/재배치 중에도 허용하려는 경우 상태 제한 변경
- Linear 외 비용 공식 또는 타워 수에 따라 동적으로 변하는 Core 가격 도입
- Laser가 AttackRange를 사용하도록 타겟 정책 변경
- Continue에서 individual modifier와 강화 레벨/다음 비용 상태를 함께 복원
- 실제 플레이 시간, 코어 도달, 유실 Gold, 타워별 실제 DPS/오버킬을 자동 수집하는 계측 또는 시뮬레이터

## 산출물 안내

- `Core9_Current_Balance_Analysis.md`: 본 보고서
- `tower_balance.csv`: 타워 기본값·공격 특성·이론 DPS
- `enemy_balance.csv`: 적 기본값·최초 등장 실제 스탯·특수 능력
- `wave_1_35.csv`: Wave 1~35 적 수/배율/간격/패턴/기대 구성/Gold 최소·기대·최대
- `gold_upgrade_levels_1_20.csv`: 모든 Gold 강화 레벨 1~20 비용·누적 비용·누적 증가량
- `upgrade_efficiency_by_tower_count.csv`: 1/2/3/5/6/7/9타워, 공통 스탯, Core Lv1~20의 동일 Gold 비교

## 핵심 코드 출처

- 시작 구성: `Assets/Script/Game/GameStartData.asset`, `Assets/Script/Game/Bootstrap/GameBootstrapper.cs`
- 타워 스탯: `Assets/Script/Tower/TowerStats.cs`, `TowerStatModifiers.cs`, `TowerAttack.cs`
- 공격 모드: `Assets/Script/Tower/Attack/*`, `Assets/Script/Projectile/*`
- 적 생성/성장: `Assets/Script/Enemy/EnemyFactory.cs`
- 특수 적: `Assets/Script/Enemy/Ability/*`, `Assets/Script/Enemy/Death/*`
- Wave: `Assets/Script/Wave/WaveDifficultyCalculator.cs`, `WavePlanGenerator.cs`, `WaveGenerationSettings.asset`
- Gold: `Assets/Script/Gold/GoldManager.cs`, `EnemyGoldRewardService.cs`, `GoldUpgradeCostUtility.cs`
- 강화 적용: `CoreGoldUpgradeManager.cs`, `TowerGoldUpgradeManager.cs`, `TowerManager.cs`
- 코어 피해/타워 선택: `Assets/Script/Core/CoreBoard.cs`, `CoreManager.cs`, `CoreBoundary.cs`
- Excel 매핑 상태: `Assets/Script/Common/Editor/DataTables/Core9DataTableDiffEngine.cs`, `Core9DataTableApplyService.cs`, `Core9DataTableValidator.cs`
