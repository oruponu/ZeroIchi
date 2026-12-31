namespace ZeroIchi.Controls;

internal sealed class WheelStepCounter
{
    private double _partialNotch;

    public int Add(double notches)
    {
        if (notches * _partialNotch < 0)
            _partialNotch = 0;

        _partialNotch += notches;
        var steps = (int)_partialNotch;
        _partialNotch -= steps;
        return steps;
    }

    public void Reset() => _partialNotch = 0;
}
