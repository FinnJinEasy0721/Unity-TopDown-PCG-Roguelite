using TopDown.Core;

namespace TopDown.Gameplay
{
    /// <summary>一局行动结束时的统计快照，交给结算界面显示。</summary>
    public struct MissionReport
    {
        public GameMode Mode;
        public bool Victory;

        /// <summary>到达的波次（第几波开始过）。</summary>
        public int Waves;

        /// <summary>累计击杀。</summary>
        public int Kills;

        /// <summary>存活时长（秒）。</summary>
        public float SurvivalSeconds;

        /// <summary>撤离区已驻留时长（秒，仅逃离模式）。</summary>
        public float EscapeSeconds;

        /// <summary>撤离所需时长（秒，仅逃离模式）。</summary>
        public float EscapeGoal;

        /// <summary>同屏存活峰值。</summary>
        public int PeakAlive;

        /// <summary>失败原因（胜利时为空）。</summary>
        public string FailureReason;
    }
}
