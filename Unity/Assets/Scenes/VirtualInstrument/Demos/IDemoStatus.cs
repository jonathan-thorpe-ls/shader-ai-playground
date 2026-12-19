namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>What a scene's script tells the <see cref="GestureOverlay"/>: a few lines under its title.</summary>
    public interface IDemoStatus
    {
        /// <summary>The lines to show, or null. Read once a frame by an overlay; it may allocate.</summary>
        string Status { get; }
    }
}
