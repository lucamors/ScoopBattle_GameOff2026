namespace ScoopBattle.Core
{
    public class RunProgress
    {
        public int Lives { get; private set; }
        public int WinsToWin { get; }
        public int Wins { get; private set; }
        public BattleOutcome LastOutcome { get; private set; }

        public RunProgress(BattleConfig config)
        {
            Lives = config.startingLives;
            WinsToWin = config.winsToWin;
        }

        public void Record(BattleOutcome outcome)
        {
            LastOutcome = outcome;
            if (outcome == BattleOutcome.PlayerWin) Wins++;
            else if (outcome == BattleOutcome.OpponentWin && Lives > 0) Lives--;
        }

        public bool IsGameOver => Lives <= 0;

        public bool IsRunWon => !IsGameOver && Wins >= WinsToWin;
    }
}
