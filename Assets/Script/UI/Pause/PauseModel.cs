using System;
using TopDown.Environment;
using TopDown.Player;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 暂停菜单的数据源：把武器、弹药、击杀/命中统计、存活时间与当前时段天气
    /// 整理成只读快照。统计靠订阅 <see cref="PlayerWeaponFire.ShotFired"/> 累加，
    /// 不改动射击逻辑；存活时间直接用 <see cref="Time.time"/>，
    /// 暂停时 timeScale=0 会让它自然停住，不需要额外的计时分支。
    /// </summary>
    public sealed class PauseModel : IDisposable
    {
        private readonly PlayerWeaponLoadout loadout;
        private readonly PlayerWeaponFire fire;
        private readonly PlayerController controller;
        private readonly float startTime;

        private int kills;
        private int shots;
        private int hits;

        public PauseModel(PlayerWeaponLoadout loadout, PlayerWeaponFire fire, PlayerController controller)
        {
            this.loadout = loadout;
            this.fire = fire;
            this.controller = controller;
            startTime = Time.time;

            if (fire != null) fire.ShotFired += OnShotFired;
        }

        public int Kills => kills;
        public int Shots => shots;
        public int Hits => hits;

        /// <summary>命中率（0..1）。按「这一发有没有打中任何可受伤目标」统计，霰弹一枪只算一次。</summary>
        public float Accuracy => shots > 0 ? hits / (float)shots : 0f;

        public float SurvivedSeconds => Mathf.Max(0f, Time.time - startTime);

        public int AmmoInMagazine => fire != null ? fire.AmmoInMagazine : 0;
        public int MagazineSize => fire != null ? fire.MagazineSize : 0;
        public bool IsReloading => fire != null && fire.IsReloading;

        public WeaponDefinition Weapon => loadout != null ? loadout.CurrentWeapon : null;
        public string WeaponName => Weapon != null ? Weapon.DisplayName : "空手";
        public bool IsArmed => Weapon != null;
        public bool IsMounted => controller != null && controller.IsMounted;

        public HandleState State
        {
            get
            {
                if (controller == null) return HandleState.Active;
                if (controller.IsMounted) return HandleState.Mounted;
                return HandleState.Active;
            }
        }

        public string SurvivedText => FormatDuration(Mathf.FloorToInt(SurvivedSeconds));

        /// <summary>把秒数格式化成 mm:ss（超过一小时为 h:mm:ss）。战况页的数字滚动也用它。</summary>
        public static string FormatDuration(int totalSeconds)
        {
            int total = Mathf.Max(0, totalSeconds);
            int hours = total / 3600;
            int minutes = total % 3600 / 60;
            int seconds = total % 60;
            return hours > 0
                ? $"{hours}:{minutes:00}:{seconds:00}"
                : $"{minutes:00}:{seconds:00}";
        }

        public string TimeOfDayText
        {
            get
            {
                TimeWeatherController weather = TimeWeatherController.Active;
                if (weather == null) return "未知";

                switch (weather.CurrentTimeOfDay)
                {
                    case TimeOfDay.Dawn: return "清晨";
                    case TimeOfDay.Morning: return "上午";
                    case TimeOfDay.Noon: return "正午";
                    case TimeOfDay.Afternoon: return "下午";
                    case TimeOfDay.Dusk: return "傍晚";
                    case TimeOfDay.Midnight: return "午夜";
                    default: return "未知";
                }
            }
        }

        public string WeatherText
        {
            get
            {
                TimeWeatherController weather = TimeWeatherController.Active;
                if (weather == null) return "未知";

                switch (weather.CurrentWeather)
                {
                    case WeatherType.Sunny: return "晴";
                    case WeatherType.Cloudy: return "阴";
                    case WeatherType.LightRain: return "小雨";
                    case WeatherType.HeavyRain: return "大雨";
                    case WeatherType.Thunderstorm: return "雷雨";
                    default: return "未知";
                }
            }
        }

        public string AccuracyText => shots > 0 ? Mathf.RoundToInt(Accuracy * 100f) + "%" : "—";
        public string AmmoText => IsArmed ? $"{AmmoInMagazine} / {MagazineSize}" : "—";
        public string StateText => IsMounted ? "炮台" : "行动中";

        private void OnShotFired(ShotReport report)
        {
            shots++;

            bool connected = report.Hits != null ? report.Hits.Length > 0 : report.HitDamageable;
            if (connected) hits++;
            if (report.Killed) kills++;
        }

        public void Dispose()
        {
            if (fire != null) fire.ShotFired -= OnShotFired;
        }

        public enum HandleState
        {
            Active,
            Mounted,
        }
    }
}
