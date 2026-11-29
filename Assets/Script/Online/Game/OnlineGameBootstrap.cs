using System.Collections;
using Mirror;
using TopDown.Player;
using TopDown.View;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TopDown.Online
{
    /// <summary>
    /// 进图引导：联机对局开始时清掉场景里预置的 Player（玩家对象统一由 Mirror 生成），
    /// 并把相机/HUD 重新绑定到本地玩家。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineGameBootstrap : MonoBehaviour
    {
        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!OnlineSession.IsMatchActive) return;
            if (string.Equals(scene.name, "MainMenu")) return;

            StartCoroutine(SetupNextFrame());
        }

        private IEnumerator SetupNextFrame()
        {
            // 等一帧：让 Mirror 先把自己的 player 对象 spawn 出来
            yield return null;

            PlayerHealth[] all = FindObjectsOfType<PlayerHealth>(true);
            for (int i = 0; i < all.Length; i++)
            {
                PlayerHealth victim = all[i];
                if (victim == null) continue;

                NetworkIdentity identity = victim.GetComponent<NetworkIdentity>();
                if (identity != null && identity.netId != 0) continue; // Mirror 管理的玩家对象

                Destroy(victim.gameObject);
            }

            // 场景预置的丧尸同样要清掉：联机丧尸统一由房主生成
            TopDown.Zombie.ZombieActor[] zombies = FindObjectsOfType<TopDown.Zombie.ZombieActor>(true);
            for (int i = 0; i < zombies.Length; i++)
            {
                TopDown.Zombie.ZombieActor zombie = zombies[i];
                if (zombie == null) continue;

                NetworkIdentity zombieIdentity = zombie.GetComponent<NetworkIdentity>();
                if (zombieIdentity != null && zombieIdentity.netId != 0) continue;

                Destroy(zombie.gameObject);
            }

            Debug.Log($"[Online] 场景 {SceneManager.GetActiveScene().name} 已清场，等待 Mirror 生成玩家");
        }

        /// <summary>把场景相机交给本地玩家（PlayerController 的兜底查找也会做一次）。</summary>
        public static void BindCameraToLocalPlayer()
        {
            OnlinePlayer local = null;

            OnlinePlayer[] players = FindObjectsOfType<OnlinePlayer>(true);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].isLocalPlayer)
                {
                    local = players[i];
                    break;
                }
            }

            if (local == null) return;

            TopDownCameraFollow follow = FindObjectOfType<TopDownCameraFollow>();
            if (follow != null) follow.SetTarget(local.transform);
        }
    }
}
