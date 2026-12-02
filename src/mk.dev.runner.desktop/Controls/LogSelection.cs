namespace mk.dev.runner.desktop.Controls
{
    public sealed record LogSelection(long AnchorSeq, int AnchorCol, long CaretSeq, int CaretCol)
    {
        private bool AnchorFirst => AnchorSeq < CaretSeq || AnchorSeq == CaretSeq && AnchorCol <= CaretCol;

        public long StartSeq => AnchorFirst ? AnchorSeq : CaretSeq;
        public int StartCol => AnchorFirst ? AnchorCol : CaretCol;
        public long EndSeq => AnchorFirst ? CaretSeq : AnchorSeq;
        public int EndCol => AnchorFirst ? CaretCol : AnchorCol;

        public bool IsEmpty => AnchorSeq == CaretSeq && AnchorCol == CaretCol;

        public (int start, int end)? On(long seq, int length)
        {
            if (IsEmpty || seq < StartSeq || seq > EndSeq)
                return null;
            var start = seq == StartSeq ? Math.Min(StartCol, length) : 0;
            var end = seq == EndSeq ? Math.Min(EndCol, length) : length;
            return end > start ? (start, end) : null;
        }
    }
}
