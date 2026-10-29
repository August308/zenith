namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Marker interface cho SignalR Hub — dùng với IHubContext[IZenithHubMarker] 
/// để Infrastructure không cần reference Zenith.Web.
/// Đăng ký trong Program.cs: builder.Services.AddSignalR() → MapHub[NotificationHub]()
/// </summary>
public interface IZenithHubMarker { }
