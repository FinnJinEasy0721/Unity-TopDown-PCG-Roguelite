using System.Collections;
using TopDown.UI;
using UnityEngine;

namespace TopDown.Online.Probe
{
    /// <summary>
    /// 测试用：带 -onlineJoin IP 参数启动时，自动加入指定房间并打开房间页。
    /// 用于同机双开验证大厅流程（不带参数时完全不做事）。
    /// </summary>
    public sealed class OnlineAutoJoin : MonoBehaviour
    {
        private void Start()
        {
            string address = ReadArg("onlineJoin");
            if (string.IsNullOrWhiteSpace(address)) return;

            StartCoroutine(Run(address, ReadArg("password") ?? string.Empty));
        }

        private IEnumerator Run(string address, string password)
        {
            yield return new WaitForSecondsRealtime(1.5f);

            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby == null)
            {
                Debug.LogError("[AUTOJOIN] no NetworkLobby");
                yield break;
            }

            lobby.JoinRoom(address, password);
            Debug.Log($"[AUTOJOIN] joining {address} password='{password}'");

            float deadline = Time.unscaledTime + 15f;
            while (Time.unscaledTime < deadline)
            {
                if (lobby.IsConnected && lobby.MemberCount > 0)
                {
                    Debug.Log($"[AUTOJOIN] joined members={lobby.MemberCount} room='{lobby.RoomName}' id={lobby.RoomId}");
                    MenuRoot root = FindObjectOfType<MenuRoot>();
                    if (root != null) root.OpenOnlineRoom();
                    yield break;
                }

                yield return null;
            }

            Debug.LogError("[AUTOJOIN] timeout");
        }

        private static string ReadArg(string key)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-" + key) return args[i + 1];
            }

            return null;
        }
    }
}
