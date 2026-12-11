using System;
using UnityEngine;

/// <summary>
/// (partial) CHUỖI ĐÒN (combo) cho boss: thay vì mỗi lần ra 1 đòn, quái ra cả một chuỗi đòn nối nhau
/// (vd Attack1 → Attack2 → Attack1), mỗi chuỗi có trọng số (xác suất) riêng.
///
/// - Một chuỗi KHẢ DỤNG khi người chơi ở trong tầm của đòn ĐẦU TIÊN × comboRangeFactor (mặc định 1.3).
///   Tầm của một đòn = AttackMove.reach (0 = dùng attackRange).
/// - Cách chọn: quái "định" trước một chuỗi (rút thăm theo trọng số), áp sát tới tầm của chuỗi đó,
///   rồi rút thăm lại trong các chuỗi khả dụng ở khoảng cách hiện tại (chắc chắn có chuỗi đã định).
/// - Bị gạt đòn (khựng) / choáng / chết thì bỏ phần còn lại của chuỗi.
/// Danh sách "Combos" để trống = đánh kiểu cũ (mỗi lần 1 đòn ngẫu nhiên).
/// </summary>
public partial class TrainingDummy
{
    [Serializable]
    public class AttackCombo
    {
        [Tooltip("Tên cho dễ nhìn (vd a1a2)")]
        public string name;
        [Tooltip("Các đòn lần lượt, ghi đúng State Name trong danh sách Attacks (vd Attack1, Attack2, Attack1)")]
        public string[] sequence;
        [Tooltip("Trọng số: càng lớn càng hay được chọn (2 = gấp đôi chuỗi có trọng số 1). 0 = không dùng.")]
        [Min(0f)] public float weight = 1f;
        [Tooltip("Dùng ở giai đoạn nào của boss: 0 = mọi giai đoạn, 1 = chỉ giai đoạn 1, 2 = chỉ giai đoạn 2")]
        public int phase;
    }

    /// <summary>Giai đoạn hiện tại (BossPhases đổi thành 2): chỉ dùng chuỗi có phase = 0 hoặc bằng số này.</summary>
    [HideInInspector] public int comboPhase = 1;

    [Header("Chuỗi đòn (combo)")]
    [Tooltip("Để trống = mỗi lần ra 1 đòn ngẫu nhiên (quái thường)")]
    public AttackCombo[] combos;
    [Tooltip("Chuỗi khả dụng khi người chơi cách không quá (tầm của đòn đầu tiên × hệ số này)")]
    public float comboRangeFactor = 1.3f;

    AttackCombo currentCombo;    // chuỗi đang đánh
    int comboStep;               // đang ở đòn thứ mấy của chuỗi
    AttackCombo intendedCombo;   // chuỗi định đánh (đang áp sát tới tầm của nó)

    bool UsesCombos => combos != null && combos.Length > 0;

    AttackMove FindMove(string stateName)
    {
        foreach (var m in attacks) if (m.stateName == stateName) return m;
        return null;
    }

    float MoveReach(AttackMove m) => m.reach > 0f ? m.reach : attackRange;

    bool ComboValid(AttackCombo c) =>
        c != null && c.weight > 0f && c.sequence != null && c.sequence.Length > 0 && FindMove(c.sequence[0]) != null
        && (c.phase == 0 || c.phase == comboPhase);

    /// <summary>Tầm khả dụng của chuỗi = tầm đòn đầu × comboRangeFactor.</summary>
    float ComboRange(AttackCombo c) => MoveReach(FindMove(c.sequence[0])) * comboRangeFactor;

    // Rút thăm theo trọng số trong các chuỗi hợp lệ, maxDist < 0 = không lọc theo khoảng cách
    AttackCombo PickCombo(float maxDist)
    {
        float total = 0f;
        foreach (var c in combos) if (ComboValid(c) && (maxDist < 0f || maxDist <= ComboRange(c))) total += c.weight;
        if (total <= 0f) return null;
        float r = UnityEngine.Random.value * total;
        foreach (var c in combos)
        {
            if (!ComboValid(c) || (maxDist >= 0f && maxDist > ComboRange(c))) continue;
            r -= c.weight;
            if (r <= 0f) return c;
        }
        return null;
    }

    /// <summary>Khoảng cách cần áp sát tới: hơi trong tầm của chuỗi đã định.</summary>
    float ComboApproachDistance()
    {
        if (!ComboValid(intendedCombo)) intendedCombo = PickCombo(-1f);
        return intendedCombo == null ? attackRange * approachFactor : ComboRange(intendedCombo) * 0.9f;
    }

    /// <summary>Đã vào tầm của chuỗi định đánh chưa.</summary>
    bool IntendedComboInRange(float dist)
    {
        if (!ComboValid(intendedCombo)) intendedCombo = PickCombo(-1f);
        return intendedCombo != null && dist <= ComboRange(intendedCombo);
    }

    /// <summary>Bắt đầu một chuỗi khả dụng ở khoảng cách hiện tại. Trả về false nếu không có chuỗi nào.</summary>
    bool StartCombo()
    {
        var c = PickCombo(DistanceToTarget());
        if (c == null) return false;
        currentCombo = c;
        comboStep = 0;
        intendedCombo = null;   // đánh xong chuỗi này thì định chuỗi mới
        StartMove(FindMove(c.sequence[0]));
        return true;
    }

    /// <summary>Đòn hiện tại xong: còn đòn tiếp trong chuỗi thì ra luôn (trả về true).</summary>
    bool NextComboMove()
    {
        if (currentCombo == null) return false;
        while (++comboStep < currentCombo.sequence.Length)
        {
            var m = FindMove(currentCombo.sequence[comboStep]);
            if (m != null) { StartMove(m); return true; }
        }
        currentCombo = null;
        return false;
    }

    protected void CancelCombo() => currentCombo = null;
}
