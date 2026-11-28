namespace Ars.Core;

public sealed class AltTap
{
    bool down;
    bool standalone;

    public void Press(bool eligible)
    {
        if (down) return;
        down = true;
        standalone = eligible;
    }

    public void OtherKeyPressed() => standalone = false;

    public bool Release()
    {
        bool sample = down && standalone;
        down = standalone = false;
        return sample;
    }
}
