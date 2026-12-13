namespace ISL.Application.Profile;

public record ChangePasswordRequest(string CurrentPassword, string NewPassword, string ConfirmNewPassword);