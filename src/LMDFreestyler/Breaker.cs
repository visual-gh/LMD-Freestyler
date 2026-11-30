namespace LMDFreestyler;

/// <summary>Turns one part of the mod off at its first exception, so a broken part hands the bike or rider back to the game
/// instead of throwing every frame.</summary>
internal sealed class Breaker
{
    private bool _warningLogged;

    public bool Tripped { get; private set; }

    public void Trip(string part, Exception e)
    {
        if (Tripped)
        {
            return;
        }

        Tripped = true;
        Mod.Log.Warning(part + " off: " + e.Message);
    }

    public void WarnOnce(string message)
    {
        if (_warningLogged)
        {
            return;
        }

        _warningLogged = true;
        Mod.Log.Warning(message);
    }
}
