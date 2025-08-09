namespace ChessTitansToPGN.Pages
{
    public partial class IndexModel
    {
        private class Turn
        {
            private readonly int _TurnNumber;
            public Move BlackMove = new Move();
            public Move WhiteMove = new Move();

            public Turn(int TurnNumber)
            {
                _TurnNumber = TurnNumber;
            }

            public int TurnNumber
            {
                get
                {
                    return _TurnNumber;
                }
            }
        }
    }
}