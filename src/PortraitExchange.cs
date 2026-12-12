namespace ValheimNewUI;

// One exchange per remote character. The version is an opaque cache key for
// compatibility with clients that hash a different subset of the pixels.
internal sealed class PortraitExchange
{
    private int displayed, requested;
    private float nextRequest;

    internal bool ShouldRequest(int version, float now)
    {
        if (version != requested) requested = 0;
        if (version == 0) displayed = 0;
        if (version == displayed || now < nextRequest) return false;
        nextRequest = now + 5;
        requested = version;
        return true;
    }

    internal bool Accept(int version)
    {
        if (version == 0 || version != requested) return false;
        displayed = version;
        requested = 0;
        return true;
    }
}
