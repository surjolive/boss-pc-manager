namespace BossPcManager.Models;

public interface IUserInteraction
{
    bool Confirm(string title, string message);
    void Notify(string title, string message);
    string? PickFolder(string title);
    string? PickSaveFile(string title, string suggestedFileName);
}