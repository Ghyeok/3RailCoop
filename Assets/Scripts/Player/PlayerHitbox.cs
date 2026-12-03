using System;
using UnityEngine;

/// <summary>
/// 플레이어가 장애물에 닿으면 알린다. 플레이어는 transform으로 움직이므로 kinematic Rigidbody와 트리거 콜라이더가 필요하다.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerHitbox : MonoBehaviour
{
    /// <summary>장애물에 닿은 히트박스를 넘긴다. 같은 물리 단계에 두 플레이어가 함께 닿을 수 있다.</summary>
    public event Action<PlayerHitbox> HitObstacle;

    private void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<Obstacle>() != null) HitObstacle?.Invoke(this);
    }
}
