using TopDown.Environment;
using TopDown.Vehicle;
using TopDown.Zombie;
using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 主菜单背景的氛围总控：把场景里的警灯、旋翼、丧尸 AI 与天气雨的覆盖范围
    /// 一次性调成“封锁区夜景”的状态。放在 MenuCityBackdrop 根上，子级会自动收集。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuBackdropAtmosphere : MonoBehaviour
    {
        [Header("雨")]
        [Tooltip("天气控制器创建的雨盒会跟随主相机（这里是背景相机），需要覆盖整个正交视野")]
        [SerializeField, Min(1f)] private float rainBoxSize = 180f;
        [SerializeField, Min(0f)] private float rainBoxHeight = 28f;

        [Header("紧迫感")]
        [SerializeField] private bool enablePoliceLights = true;
        [SerializeField] private bool startRotors = true;
        [SerializeField] private bool freezeZombies = true;

        private void Start()
        {
            if (freezeZombies)
            {
                // ZombieBrain 是纯逻辑类，由 ZombieActor 驱动；停掉 Actor 只留模型与待机动画
                foreach (ZombieActor actor in GetComponentsInChildren<ZombieActor>(true))
                {
                    if (actor != null) actor.enabled = false;
                }

                foreach (ZombieHealthBar bar in GetComponentsInChildren<ZombieHealthBar>(true))
                {
                    if (bar != null) bar.enabled = false;
                }

                foreach (Rigidbody body in GetComponentsInChildren<Rigidbody>(true))
                {
                    if (body == null) continue;
                    body.isKinematic = true;
                    body.detectCollisions = false;
                }
            }

            foreach (ProceduralRain rain in GetComponentsInChildren<ProceduralRain>(true))
            {
                if (rain == null) continue;

                // 雨盒固定在楼群中心，不跟随背景相机；否则雨会一直悬在相机所在的天空高度
                Transform anchor = transform.Find("CityGroup");
                rain.SetFollowTarget(anchor != null ? anchor : transform);
                rain.SetBoxSize(rainBoxSize, rainBoxHeight);
            }

            if (enablePoliceLights)
            {
                foreach (EmergencyLightController lights in GetComponentsInChildren<EmergencyLightController>(true))
                {
                    if (lights != null) lights.SetMode(EmergencyLightMode.Alternate);
                }
            }

            if (startRotors)
            {
                foreach (RotorSpinner rotor in GetComponentsInChildren<RotorSpinner>(true))
                {
                    if (rotor != null) rotor.StartSpin();
                }
            }
        }
    }
}
