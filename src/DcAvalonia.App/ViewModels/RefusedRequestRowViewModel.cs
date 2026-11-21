using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows the last refused request of one user, with buttons to allow or block the user.
/// </summary>
public sealed class RefusedRequestRowViewModel
{
    /// <summary>
    /// Constructor that stores the request and the actions of the two buttons.
    /// </summary>
    public RefusedRequestRowViewModel(RefusedRequest request, Action<RefusedRequest> allow, Action<RefusedRequest> block)
    {
        this.Request = request;
        this._allow = allow;
        this._block = block;
        this.OnAllowCommand = new(this.OnAllow);
        this.OnBlockCommand = new(this.OnBlock);
    }

    /// <summary>
    /// Method that puts the user on the allowed list.
    /// </summary>
    private void OnAllow()
    {
        this._allow(this.Request);
    }

    /// <summary>
    /// Method that asks how the user is blocked.
    /// </summary>
    private void OnBlock()
    {
        this._block(this.Request);
    }

    /// <summary>
    /// The refused request.
    /// </summary>
    public RefusedRequest Request { get; }

    /// <summary>
    /// Command to allow the user.
    /// </summary>
    public RelayCommand OnAllowCommand { get; }

    /// <summary>
    /// Command to block the user.
    /// </summary>
    public RelayCommand OnBlockCommand { get; }

    /// <summary>
    /// Nick of the user.
    /// </summary>
    public String Nick => this.Request.Nick;

    /// <summary>
    /// Whether the user can still be blocked, which is not the case once the user is blocked.
    /// </summary>
    public bool CanBlock => this.Request.Reason != UploadResult.Blocked;

    /// <summary>
    /// Hub, requested file, reason and time.
    /// </summary>
    public String DetailText
    {
        get
        {
            String reason = this.Request.Reason switch
            {
                UploadResult.Blocked => "user is blocked",
                UploadResult.FileBlocked => "file is blocked",
                _ => "user is not allowed",
            };
            String time = this.Request.RefusedAt.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            String address = this.Request.Ip.Length > 0 ? $", {this.Request.Ip}" : String.Empty;
            return $"{this.Request.HubName}{address}: {this.Request.FileName}, {reason}, at {time}";
        }
    }

    private readonly Action<RefusedRequest> _allow;
    private readonly Action<RefusedRequest> _block;
}
