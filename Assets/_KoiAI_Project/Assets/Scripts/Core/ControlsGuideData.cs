using System;
using System.Collections.Generic;

namespace KoiAI.Core
{
    [Serializable]
    public readonly struct ControlEntry
    {
        public string KeyLabel { get; }
        public string Description { get; }

        public ControlEntry(string keyLabel, string description)
        {
            KeyLabel = keyLabel;
            Description = description;
        }
    }

    [Serializable]
    public readonly struct ControlCategory
    {
        public string Title { get; }
        public IReadOnlyList<ControlEntry> Entries { get; }

        public ControlCategory(string title, params ControlEntry[] entries)
        {
            Title = title;
            Entries = entries;
        }
    }

    public static class ControlsGuideData
    {
        public static readonly IReadOnlyList<ControlCategory> Categories = new[]
        {
            new ControlCategory(
                "기본 이동 및 시점",
                new ControlEntry("W / A / S / D 또는 방향키", "캐릭터 이동"),
                new ControlEntry("Space", "점프"),
                new ControlEntry("마우스 이동", "카메라 시점 조작"),
                new ControlEntry("Tab", "캐릭터 전환 (Koi ↔ Roi, 구출 후 사용)")
            ),
            new ControlCategory(
                "전투 및 무기",
                new ControlEntry("마우스 좌클릭", "공격 / 무기 발사"),
                new ControlEntry("마우스 우클릭 (홀드)", "원거리 무기 / 투사체 조준"),
                new ControlEntry("R", "무기 장전")
            ),
            new ControlCategory(
                "아이템 및 인벤토리",
                new ControlEntry("1 ~ 9", "장착 슬롯 선택 (무기 / 장비)"),
                new ControlEntry("Q / E", "보조 아이템 슬롯 전환"),
                new ControlEntry("F", "선택한 아이템 사용 / 무기 속성 조합"),
                new ControlEntry("T", "주변 드랍 아이템 획득"),
                new ControlEntry("마우스 휠", "드랍 아이템 목록 선택 스크롤"),
                new ControlEntry("Z", "현재 장착 아이템 버리기")
            ),
            new ControlCategory(
                "상호작용 및 특수 기능",
                new ControlEntry("B", "오브젝트 상호작용 (상자, 모니터, 산소 발생기, Roi 구출)"),
                new ControlEntry("V", "탐지 칩 사용 (적 / 오브젝트 감지)"),
                new ControlEntry("G", "웨이포인트 경로 안내 표시 전환"),
                new ControlEntry("A / D", "모니터 해킹 바 좌 / 우 이동 (해킹 중)"),
                new ControlEntry("Space (홀드)", "산소 발생기 핸드휠 돌리기 (조작 중)")
            ),
            new ControlCategory(
                "시스템 및 UI",
                new ControlEntry("ESC", "일시정지 메뉴 열기 / 닫기"),
                new ControlEntry("C", "현재 팝업 창 닫기 (취소)")
            )
        };
    }
}
