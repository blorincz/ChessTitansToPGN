using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChessTitansToPGN.Pages
{
    [RequestSizeLimit(10 * 1024 * 1024)] // 10MB
    public partial class IndexModel : PageModel
    {
        private Dictionary<string, Piece> Board;
        private PGN Game;
        private string _enPassantSquare;

        [BindProperty]
        [Required(ErrorMessage = "Please select a file")]
        public IFormFile UploadedFile { get; set; }

        [TempData]
        public string UploadStatus { get; set; }

        [TempData]
        public string PGNText { get; set; }

        public void OnGet()
        {
        }

        [BindProperty]
        public bool AutoConvert { get; set; } = true;

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
            {
                return Page();
            }

            var fileName = UploadedFile.FileName;

            if (!Path.GetExtension(fileName).Equals(".chesstitanssave-ms", StringComparison.InvariantCultureIgnoreCase))
            {
                UploadStatus = $"The file '{fileName}' was not uploaded because it is not a Chess Titans saved game.";
                return Page();
            }

            try
            {
                using var tempFile = await CreateTempFileFromUploadAsync(UploadedFile);
                if (ConvertTitansToPGN(tempFile.Path))
                {
                    UploadStatus = $"The file '{fileName}' was uploaded and converted successfully.";
                }
                else
                {
                    UploadStatus = $"The file '{fileName}' was uploaded but PGN conversion failed.";
                }
            }
            catch (Exception ex)
            {
                UploadStatus = $"An error occurred while processing the file '{fileName}': {ex.Message}";
            }

            return Page();
        }

        private async Task<TempFile> CreateTempFileFromUploadAsync(IFormFile uploadedFile)
        {
            // Validate file size (e.g., 5MB max)
            const int maxFileSize = 5 * 1024 * 1024;
            if (uploadedFile.Length > maxFileSize)
            {
                throw new InvalidOperationException("File size exceeds maximum allowed");
            }

            // Create temp file with original extension for processing
            var tempFile = new TempFile(Path.GetExtension(uploadedFile.FileName));

            try
            {
                using (var stream = new FileStream(tempFile.Path, FileMode.Create))
                {
                    await uploadedFile.CopyToAsync(stream);
                }

                // Additional security check - verify it's a valid file if possible
                if (!IsValidChessFile(tempFile.Path))
                {
                    throw new InvalidOperationException("Invalid file content");
                }

                return tempFile;
            }
            catch
            {
                tempFile.Dispose();
                throw;
            }
        }

        private bool IsValidChessFile(string filePath)
        {
            try
            {
                // Simple check - verify the file contains chess data markers
                var content = System.IO.File.ReadAllText(filePath);
                return content.Contains("[Event") && content.Contains("[Site");
            }
            catch
            {
                return false;
            }
        }

        private bool ConvertTitansToPGN(string savePath)
        {
            InitializeBoard();
            string[] a = ParsedFile(savePath).Split(["\n"], StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < (a.Length - 1); i++)
            {
                Game.Header = Game.Header + a[i] + "\n";
            }
            string[] m = a[^1].Split([' '], StringSplitOptions.RemoveEmptyEntries);
            List<Move> moves = new List<Move>();
            foreach (string mv in m)
            {
                Move move = new Move(mv);
                moves.Add(move);
            }
            bool IsWhiteMove = true;
            int currentTurn = 0;
            _enPassantSquare = null;

            foreach (Move move in moves)
            {
                // The board state must be updated for each move before PGN is generated
                // as PGN generation depends on the piece positions on the board.
                move.PGN = ConvertToPGN(move.From.SAN, move.To.SAN, move.PromoteTo);

                if (IsWhiteMove)
                {
                    Game.Turns.Add(new Turn(currentTurn + 1));
                    Game.Turns[currentTurn].WhiteMove = move;
                    IsWhiteMove = false;
                }
                else
                {
                    Game.Turns[currentTurn].BlackMove = move;
                    currentTurn++;
                    IsWhiteMove = true;
                }
            }
            PGNText = Game.Header;
            foreach (Turn Turn in Game.Turns)
            {
                PGNText = PGNText + Turn.TurnNumber.ToString() + ". " + Turn.WhiteMove.PGN + " " + Turn.BlackMove.PGN + "\r\n";
            }
            return true;
        }

        private string ConvertToPGN(string FromSquare, string ToSquare, string PromoteTo)
        {
            string pgn;
            bool pieceTaken = Board.ContainsKey(ToSquare);
            Piece FromPiece = Board[FromSquare];
            string disambiguatingNotation = Disambiguate(FromPiece, ToSquare);

            // Handle en passant as a special case before other pawn moves.
            // An en passant capture is a pawn move to an empty square that matches the en passant target square.
            if (FromPiece.Class.Name == ChessPieceNames.Pawn && !pieceTaken && ToSquare == _enPassantSquare)
            {
                pgn = FromPiece.Square.File + "x" + ToSquare;
                // Update board state for en passant: remove the captured pawn
                // The captured pawn is on the same file as the destination square, but on the starting rank of the pawn that just moved.
                string capturedPawnSquare = ToSquare[0].ToString() + FromSquare[1].ToString();
                Board.Remove(capturedPawnSquare);
            }
            // Correctly handle PGN notation for different piece types and moves.
            else if (FromPiece.Class.Name == ChessPieceNames.Pawn)
            {
                if (pieceTaken)
                {
                    pgn = FromPiece.Square.File + "x" + ToSquare;
                }
                else if (!string.IsNullOrEmpty(PromoteTo))
                {
                    // Correct promotion syntax is `square=Piece`
                    pgn = ToSquare + "=" + PromotionClass(PromoteTo).PGN;
                }
                else
                {
                    pgn = ToSquare;
                }
            }
            else
            {
                pgn = FromPiece.Class.PGN + disambiguatingNotation + (pieceTaken ? "x" : "") + ToSquare;
            }

            // Update board state after PGN has been determined
            // This is crucial for subsequent PGN generation.
            Piece pieceToMove = FromPiece;
            if (!string.IsNullOrEmpty(PromoteTo))
            {
                // To avoid the compiler error, we create a new Piece
                // with the promoted class and the original piece's properties.
                PieceClass newClass = PromotionClass(PromoteTo);
                pieceToMove = new Piece(FromPiece.Square.SAN, newClass, FromPiece.Color, FromPiece.Side);
            }

            Board.Remove(FromSquare);
            Board[ToSquare] = pieceToMove;
            pieceToMove.Square.SAN = ToSquare;

            // Handle castling as a special case
            string move = FromSquare + ToSquare;
            if (move == "e1g1")
            {
                pgn = "O-O";
                // Move the rook for castling
                Piece rook = Board["h1"];
                Board.Remove("h1");
                Board.Add("f1", rook);
                rook.Square.SAN = "f1";
            }
            else if (move == "e1c1")
            {
                pgn = "O-O-O";
                // Move the rook for castling
                Piece rook = Board["a1"];
                Board.Remove("a1");
                Board.Add("d1", rook);
                rook.Square.SAN = "d1";
            }
            else if (move == "e8g8")
            {
                pgn = "O-O";
                // Move the rook for castling
                Piece rook = Board["h8"];
                Board.Remove("h8");
                Board.Add("f8", rook);
                rook.Square.SAN = "f8";
            }
            else if (move == "e8c8")
            {
                pgn = "O-O-O";
                // Move the rook for castling
                Piece rook = Board["a8"];
                Board.Remove("a8");
                Board.Add("d8", rook);
                rook.Square.SAN = "d8";
            }

            // Set the en passant square for the next turn if this was a two-square pawn push.
            // Otherwise, reset it.
            if (FromPiece.Class.Name == ChessPieceNames.Pawn && Math.Abs(new Square(ToSquare).iRank - new Square(FromSquare).iRank) == 2)
            {
                int passedRank = FromPiece.Color == ChessColors.White ? new Square(FromSquare).iRank + 1 : new Square(FromSquare).iRank - 1;
                _enPassantSquare = new Square(new Square(ToSquare).iFile, passedRank).SAN;
            }
            else
            {
                _enPassantSquare = null;
            }

            if (OpponentInCheck(FromPiece.Color))
            {
                pgn = pgn + "+";
            }
            return pgn;
        }

        private string Disambiguate(Piece FromPiece, string ToSquare)
        {
            // Pawns and Kings don't require disambiguation
            if (FromPiece.Class.Name == ChessPieceNames.Pawn || FromPiece.Class.Name == ChessPieceNames.King)
            {
                return "";
            }

            // Find all pieces of the same type and color that can also move to the destination square
            var otherPieces = Board.Values
                .Where(p => p.Color == FromPiece.Color &&
                            p.Class.Name == FromPiece.Class.Name &&
                            p.Square.SAN != FromPiece.Square.SAN &&
                            FindAllMoves(p).Exists(s => s.SAN == ToSquare))
                .ToList();

            // If no other pieces can make the same move, no disambiguation is needed.
            if (otherPieces.Count == 0)
            {
                return "";
            }

            // Check if disambiguation by file is sufficient.
            // It is sufficient if none of the other pieces share the same file.
            if (!otherPieces.Any(p => p.Square.File == FromPiece.Square.File))
            {
                return FromPiece.Square.File;
            }

            // Check if disambiguation by rank is sufficient.
            // It is sufficient if none of the other pieces share the same rank.
            if (!otherPieces.Any(p => p.Square.Rank == FromPiece.Square.Rank))
            {
                return FromPiece.Square.Rank;
            }

            // If both file and rank are required for disambiguation, use the full source square.
            return FromPiece.Square.SAN;
        }

        private List<Square> FindAllMoves(Piece Piece)
        {
            List<Square> moves = [];
            var (iFile, iRank) = (Piece.Square.iFile, Piece.Square.iRank);
            var vectors = Piece.Class.CaptureVectors;
            bool isWhite = Piece.Color == ChessColors.White;

            if (Piece.Class.IterativeMovement)
            {
                // Logic for iterative pieces like Rook, Bishop, Queen
                foreach (var vector in vectors)
                {
                    for (int i = 1; i <= 8; i++)
                    {
                        int newFile = iFile + vector.dx * i;
                        int newRank = iRank + vector.dy * i;

                        // Check if the move is within the board
                        if (IsOutsideBoard(newFile, newRank))
                        {
                            break;
                        }

                        Square newSquare = new(newFile, newRank);

                        // Check if the new square contains a piece
                        if (Board.ContainsKey(newSquare.SAN))
                        {
                            // If it's an opponent's piece, it's a valid capture. Stop after capture.
                            if (Board[newSquare.SAN].Color != Piece.Color)
                            {
                                moves.Add(newSquare);
                            }
                            break; // Stop at the first piece encountered
                        }
                        else
                        {
                            // If it's an empty square, it's a valid move.
                            moves.Add(newSquare);
                        }
                    }
                }
            }
            else
            {
                // Logic for non-iterative pieces like Knight, King, and Pawn captures
                foreach (var vector in vectors)
                {
                    int newFile = iFile + vector.dx;
                    int newRank = iRank + vector.dy;

                    // Check if the new position is on the board
                    if (!IsOutsideBoard(newFile, newRank))
                    {
                        Square newSquare = new(newFile, newRank);

                        // Check if the new square is a valid capture or empty for non-pawn pieces
                        if (Piece.Class.Name == ChessPieceNames.Pawn)
                        {
                            // Pawns have a special capture rule. Check if it's an opponent piece.
                            if (Board.TryGetValue(newSquare.SAN, out Piece value) && value.Color != Piece.Color)
                            {
                                moves.Add(newSquare);
                            }
                            // Add logic to check for a potential en passant capture
                            else if (newSquare.SAN == _enPassantSquare)
                            {
                                moves.Add(newSquare);
                            }
                        }
                        else if (Board.ContainsKey(newSquare.SAN))
                        {
                            // For other pieces, if the square contains a piece of a different color, it's a valid capture.
                            if (Board[newSquare.SAN].Color != Piece.Color)
                            {
                                moves.Add(newSquare);
                            }
                        }
                        else
                        {
                            // If the square is empty, it's a valid non-capturing move.
                            moves.Add(newSquare);
                        }
                    }
                }

                // Add non-capturing pawn moves separately as they don't follow a vector pattern
                if (Piece.Class.Name == ChessPieceNames.Pawn)
                {
                    int direction = isWhite ? 1 : -1;
                    Square forwardOne = new(iFile, iRank + direction);

                    if (!Board.ContainsKey(forwardOne.SAN))
                    {
                        moves.Add(forwardOne);

                        // Check for the two-square move from the starting rank
                        if ((isWhite && iRank == 2) || (!isWhite && iRank == 7))
                        {
                            Square forwardTwo = new(iFile, iRank + 2 * direction);
                            if (!Board.ContainsKey(forwardTwo.SAN))
                            {
                                moves.Add(forwardTwo);
                            }
                        }
                    }
                }
            }

            return moves;
        }

        private bool IsOutsideBoard(int newFile, int newRank)
        {
            return (newFile < 1 || newFile > 8 || newRank < 1 || newRank > 8);
        }

        private string ParsedFile(string savePath)
        {
            FileStream fileStream = new(savePath, FileMode.Open);
            byte[] fileBytes = new byte[fileStream.Length];
            fileStream.Read(fileBytes, 0, (int)fileStream.Length);
            string fileString = new ASCIIEncoding().GetString(fileBytes);
            int indexNotation = fileString.IndexOf("[Event");
            if (indexNotation > -1)
            {
                return fileString.Substring(indexNotation);
            }
            return string.Empty;
        }

        private PieceClass PromotionClass(string PGN)
        {
            return PGN switch
            {
                "R" => new Rook(),
                "N" => new Knight(),
                "B" => new Bishop(),
                _ => new Queen(),
            };
        }

        private void InitializeBoard()
        {
            Game = new PGN();
            Board = new Dictionary<string, Piece>
            {
                { "a1", new Piece("a1", new Rook()) },
                { "b1", new Piece("b1", new Knight()) },
                { "c1", new Piece("c1", new Bishop()) },
                { "d1", new Piece("d1", new Queen()) },
                { "e1", new Piece("e1", new King(), ChessSide.Kingside) },
                { "f1", new Piece("f1", new Bishop(), ChessSide.Kingside) },
                { "g1", new Piece("g1", new Knight(), ChessSide.Kingside) },
                { "h1", new Piece("h1", new Rook(), ChessSide.Kingside) },
                { "a2", new Piece("a2") },
                { "b2", new Piece("b2") },
                { "c2", new Piece("c2") },
                { "d2", new Piece("d2") },
                { "e2", new Piece("e2", ChessSide.Kingside) },
                { "f2", new Piece("f2", ChessSide.Kingside) },
                { "g2", new Piece("g2", ChessSide.Kingside) },
                { "h2", new Piece("h2", ChessSide.Kingside) },
                { "a8", new Piece("a8", new Rook(), ChessColors.Black) },
                { "b8", new Piece("b8", new Knight(), ChessColors.Black) },
                { "c8", new Piece("c8", new Bishop(), ChessColors.Black) },
                { "d8", new Piece("d8", new Queen(), ChessColors.Black) },
                { "e8", new Piece("e8", new King(), ChessColors.Black, ChessSide.Kingside) },
                { "f8", new Piece("f8", new Bishop(), ChessColors.Black, ChessSide.Kingside) },
                { "g8", new Piece("g8", new Knight(), ChessColors.Black, ChessSide.Kingside) },
                { "h8", new Piece("h8", new Rook(), ChessColors.Black, ChessSide.Kingside) },
                { "a7", new Piece("a7", ChessColors.Black) },
                { "b7", new Piece("b7", ChessColors.Black) },
                { "c7", new Piece("c7", ChessColors.Black) },
                { "d7", new Piece("d7", ChessColors.Black) },
                { "e7", new Piece("e7", ChessColors.Black, ChessSide.Kingside) },
                { "f7", new Piece("f7", ChessColors.Black, ChessSide.Kingside) },
                { "g7", new Piece("g7", ChessColors.Black, ChessSide.Kingside) },
                { "h7", new Piece("h7", ChessColors.Black, ChessSide.Kingside) }
            };
        }

        private bool OpponentInCheck(ChessColors Color)
        {
            ChessColors OpponentColor = (Color == ChessColors.White) ? ChessColors.Black : ChessColors.White;
            Square KingSquare = Board.Values.FirstOrDefault(p => p.Class.Name == ChessPieceNames.King && p.Color == OpponentColor)?.Square;
            return Board.Values.Any(p =>
            // We only care about the current player's pieces
            p.Color == Color &&
            // And if any of their moves can capture the opponent's king
            FindAllMoves(p).Exists(move => move.SAN == KingSquare.SAN));
        }
    }
}
