namespace ChessTitansToPGN.Pages
{
    public partial class IndexModel
    {
        private abstract class PieceClass
        {
            protected PieceClass()
            {
            }

            public abstract List<Vector> CaptureVectors { get; }

            public abstract bool IterativeMovement { get; }

            public abstract ChessPieceNames Name { get; }

            public abstract string PGN { get; }
        }
    }
}