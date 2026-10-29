using Xunit;
using Zenith.Application.Features.Admin;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-11, đợt 10) Mọi đường có thể làm hệ thống mất hết Admin phải bị chặn.</summary>
public class AdminRulesTests
{
    private static readonly Guid Toi = Guid.NewGuid(), Ban = Guid.NewGuid();

    [Fact] public void CapQuyenChoSinhVien_DuocPhep() => Assert.Null(AdminRules.CheckRoleChange(Toi, Ban, false, true, true, 1));
    [Fact] public void TuThuQuyenMinh_BiChan() => Assert.NotNull(AdminRules.CheckRoleChange(Toi, Toi, true, false, true, 5));
    [Fact] public void ThuQuyenAdminCuoiCung_BiChan() => Assert.NotNull(AdminRules.CheckRoleChange(Toi, Ban, true, false, true, 1));
    [Fact] public void ThuQuyenKhiConAdminKhac_DuocPhep() => Assert.Null(AdminRules.CheckRoleChange(Toi, Ban, true, false, true, 2));
    [Fact] public void CapQuyenChoTaiKhoanBiKhoa_BiChan() => Assert.NotNull(AdminRules.CheckRoleChange(Toi, Ban, false, true, false, 1));
    [Fact] public void ThuQuyenAdminDaBiKhoa_KhongTinhVaoAdminHoatDong() => Assert.Null(AdminRules.CheckRoleChange(Toi, Ban, true, false, false, 1));
    [Fact] public void TuKhoaMinh_BiChan() => Assert.NotNull(AdminRules.CheckActiveChange(Toi, Toi, true, false, true, 3));
    [Fact] public void KhoaAdminCuoiCung_BiChan() => Assert.NotNull(AdminRules.CheckActiveChange(Toi, Ban, true, false, true, 1));
    [Fact] public void KhoaSinhVien_DuocPhep() => Assert.Null(AdminRules.CheckActiveChange(Toi, Ban, false, false, true, 1));
    [Fact] public void ThaoTacKhongDoiGi_BaoLoi() => Assert.NotNull(AdminRules.CheckActiveChange(Toi, Ban, false, true, true, 1));
}
