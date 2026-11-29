using ZeroIchi.Models;

namespace ZeroIchi.Services;

public interface IWindowPlacementStore
{
    WindowPlacement? Load();
    void Save(WindowPlacement placement);
}
