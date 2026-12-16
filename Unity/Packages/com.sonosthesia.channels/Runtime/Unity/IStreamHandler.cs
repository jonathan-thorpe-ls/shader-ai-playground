namespace Sonosthesia.Channels
{
    /// <summary>
    /// A component on a pooled object that is given one stream for as long as it lasts, tail
    /// included (Design §11.1). A <see cref="StreamPool"/> finds the handlers of an object once,
    /// when it makes the object, and calls them from the channel's step: begin (the setup),
    /// update once per frame while the stream is live or released, end with its reason, and free
    /// (the teardown), which may come after the end by the length of the tail. Only the pool
    /// holds an object: a handler cannot keep it.
    /// </summary>
    public interface IStreamHandler
    {
        void OnStreamBegin(in StreamView stream);
        void OnStreamUpdate(in StreamView stream);
        void OnStreamEnd(in StreamView stream, StreamEndReason reason);
        void OnStreamFree();
    }
}
