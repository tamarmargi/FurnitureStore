using Store.BL.Dtos.Account;
using Store.BL.Validation;

namespace Store.Tests.Validation;

/// <summary>
/// בדיקות ה-Validators של החשבון (T-60): הרשמה, התחברות, קוד אימות, איפוס סיסמה, פרטים וכתובת, החלפת מייל, הוספת מנהלת
/// ומחיקת חשבון.
/// </summary>
public sealed class AccountValidatorsTests
{
    private const string Email = "lea@example.test";

    /// <summary>כללי הסיסמה החדשה בהרשמה: 8 עד 100 תווים ולפחות ספרה אחת.</summary>
    [Theory]
    [InlineData("abcdefg1", true)]
    [InlineData("abcdef1", false)]
    [InlineData("abcdefgh", false)]
    [InlineData("", false)]
    public void Register_PasswordRules(string password, bool valid)
    {
        var result = new RegisterRequestValidator().Validate(new RegisterRequest("לאה", Email, password, null));

        Assert.Equal(valid, result.IsValid);
        Assert.All(result.Errors, e => Assert.Equal("Password", e.PropertyName));
    }

    /// <summary>סיסמה של 100 תווים עוברת ו-101 נכשלת, בהרשמה ובאיפוס סיסמה.</summary>
    [Fact]
    public void NewPassword_MaxLength()
    {
        var hundred = new string('a', 99) + "1";
        var tooLong = hundred + "1";

        Assert.True(new RegisterRequestValidator().Validate(new RegisterRequest("לאה", Email, hundred, null)).IsValid);
        Assert.False(new RegisterRequestValidator().Validate(new RegisterRequest("לאה", Email, tooLong, null)).IsValid);
        Assert.True(new ResetPasswordRequestValidator().Validate(new ResetPasswordRequest(5, "token", hundred)).IsValid);
        Assert.False(new ResetPasswordRequestValidator().Validate(new ResetPasswordRequest(5, "token", tooLong)).IsValid);
    }

    /// <summary>בהרשמה: שם ומייל חובה; טלפון ריק מותר, וטלפון שאינו ישראלי נכשל.</summary>
    [Fact]
    public void Register_NameEmailAndPhone()
    {
        var validator = new RegisterRequestValidator();

        Assert.True(validator.Validate(new RegisterRequest("לאה", Email, "secret12", "052-7654321")).IsValid);
        Assert.True(validator.Validate(new RegisterRequest("לאה", Email, "secret12", " ")).IsValid);
        Assert.Contains(validator.Validate(new RegisterRequest("לאה", Email, "secret12", "999")).Errors, e => e.PropertyName == "Phone");
        Assert.Contains(validator.Validate(new RegisterRequest("", Email, "secret12", null)).Errors, e => e.PropertyName == "FullName");
        Assert.Contains(validator.Validate(new RegisterRequest("לאה", "lea", "secret12", null)).Errors, e => e.PropertyName == "Email");
    }

    /// <summary>בהתחברות לא בודקים את כללי הסיסמה (כדי לא לחשוף אותם), רק שהוזנה.</summary>
    [Fact]
    public void Login_DoesNotCheckPasswordRules()
    {
        var validator = new LoginRequestValidator();

        Assert.True(validator.Validate(new LoginRequest(Email, "short", false)).IsValid);
        Assert.Contains(validator.Validate(new LoginRequest(Email, "", false)).Errors, e => e.PropertyName == "Password");
        Assert.Contains(validator.Validate(new LoginRequest("", "short", false)).Errors, e => e.PropertyName == "Email");
    }

    /// <summary>קוד האימות של המנהלת הוא 6 ספרות בדיוק.</summary>
    [Theory]
    [InlineData("123456", true)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("12a456", false)]
    [InlineData("123456\n", false)]
    [InlineData("١٢٣٤٥٦", false)]
    [InlineData("", false)]
    public void TwoFactor_SixDigits(string code, bool valid)
    {
        Assert.Equal(valid, new TwoFactorRequestValidator().Validate(new TwoFactorRequest(code, false)).IsValid);
    }

    /// <summary>איפוס סיסמה בלי משתמש או בלי טוקן נכשל (קישור שבור).</summary>
    [Fact]
    public void ResetPassword_NeedsUserAndToken()
    {
        var validator = new ResetPasswordRequestValidator();

        Assert.Contains(validator.Validate(new ResetPasswordRequest(0, "token", "secret12")).Errors, e => e.PropertyName == "UserId");
        Assert.Contains(validator.Validate(new ResetPasswordRequest(5, "", "secret12")).Errors, e => e.PropertyName == "Token");
    }

    /// <summary>הכתובת השמורה: עיר ורחוב חובה, ושדות ארוכים מדי נכשלים כמו בקופה.</summary>
    [Fact]
    public void SaveAddress_Rules()
    {
        var validator = new SaveAddressRequestValidator();
        var address = new SaveAddressRequest("חיפה", "הרצל 3", null, false, null);

        Assert.True(validator.Validate(address).IsValid);
        Assert.Contains(validator.Validate(address with { City = " " }).Errors, e => e.PropertyName == "City");
        Assert.Contains(validator.Validate(address with { Street = "" }).Errors, e => e.PropertyName == "Street");
        Assert.Contains(validator.Validate(address with { Floor = new string('1', 21) }).Errors, e => e.PropertyName == "Floor");
        Assert.Contains(validator.Validate(address with { Notes = new string('א', 501) }).Errors, e => e.PropertyName == "Notes");
    }

    /// <summary>עדכון הפרטים: שם חובה ועד 200 תווים; טלפון ריק מותר, וטלפון שגוי נכשל.</summary>
    [Fact]
    public void UpdateProfile_Rules()
    {
        var validator = new UpdateProfileRequestValidator();

        Assert.True(validator.Validate(new UpdateProfileRequest("לאה", null)).IsValid);
        Assert.True(validator.Validate(new UpdateProfileRequest("לאה", "050-1234567")).IsValid);
        Assert.Contains(validator.Validate(new UpdateProfileRequest(" ", null)).Errors, e => e.PropertyName == "FullName");
        Assert.Contains(validator.Validate(new UpdateProfileRequest(new string('א', 201), null)).Errors, e => e.PropertyName == "FullName");
        Assert.Contains(validator.Validate(new UpdateProfileRequest("לאה", "999")).Errors, e => e.PropertyName == "Phone");
    }

    /// <summary>הוספת מנהלת: שם של לפחות 2 תווים אחרי חיתוך רווחים, ומייל תקין.</summary>
    [Theory]
    [InlineData("אב", Email, true)]
    [InlineData("א", Email, false)]
    [InlineData(" א ", Email, false)]
    [InlineData("אב", "admin", false)]
    public void AddAdminUser_Rules(string name, string email, bool valid)
    {
        Assert.Equal(valid, new AddAdminUserRequestValidator().Validate(new AddAdminUserRequest(name, email)).IsValid);
    }

    /// <summary>החלפת מייל: מייל חדש תקין; באישור גם משתמש וטוקן שאינו רק רווחים.</summary>
    [Fact]
    public void EmailChange_Rules()
    {
        var confirm = new ConfirmEmailChangeRequestValidator();

        Assert.True(new RequestEmailChangeRequestValidator().Validate(new RequestEmailChangeRequest(Email)).IsValid);
        Assert.False(new RequestEmailChangeRequestValidator().Validate(new RequestEmailChangeRequest("lea")).IsValid);
        Assert.True(confirm.Validate(new ConfirmEmailChangeRequest(5, Email, "token")).IsValid);
        Assert.Contains(confirm.Validate(new ConfirmEmailChangeRequest(0, Email, "token")).Errors, e => e.PropertyName == "UserId");
        Assert.Contains(confirm.Validate(new ConfirmEmailChangeRequest(5, Email, " ")).Errors, e => e.PropertyName == "Token");
        Assert.Contains(confirm.Validate(new ConfirmEmailChangeRequest(5, null, "token")).Errors, e => e.PropertyName == "NewEmail");
    }

    /// <summary>"שכחתי סיסמה" דורש מייל תקין, ומחיקת חשבון דורשת סיסמה.</summary>
    [Fact]
    public void ForgotPasswordAndDeleteAccount()
    {
        Assert.True(new ForgotPasswordRequestValidator().Validate(new ForgotPasswordRequest(Email)).IsValid);
        Assert.False(new ForgotPasswordRequestValidator().Validate(new ForgotPasswordRequest("")).IsValid);
        Assert.True(new DeleteAccountRequestValidator().Validate(new DeleteAccountRequest("anything")).IsValid);
        Assert.False(new DeleteAccountRequestValidator().Validate(new DeleteAccountRequest("")).IsValid);
    }
}
