using System.ComponentModel.DataAnnotations;

namespace SmartHome.Models
{
    public class RegisterViewModel : IValidatableObject
    {
        [Required(ErrorMessage = "Введите логин")]
        [StringLength(32, MinimumLength = 3, ErrorMessage = "Логин должен содержать от 3 до 32 символов.")]
        [RegularExpression(@"(?=[a-zA-Z0-9_.-]{0,31}[a-zA-Z0-9])[a-zA-Z0-9_.-]{3,32}", ErrorMessage = "В логине разрешены латинские буквы, цифры, точка, дефис и подчёркивание. Нужна хотя бы одна буква или цифра.")]
        public string Login { get; set; } = string.Empty;

        [Required(ErrorMessage = "Введите пароль")]
        [StringLength(128, MinimumLength = 8, ErrorMessage = "Пароль должен содержать от 8 до 128 символов.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Введите электронную почту.")]
        [StringLength(254, ErrorMessage = "Адрес слишком длинный.")]
        [EmailAddress(ErrorMessage = "Введите корректный адрес электронной почты.")]
        [RegularExpression(@"[^\s@]+@[^\s@]+\.[^\s@.]+", ErrorMessage = "Введите адрес электронной почты, например name@example.com.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Введите ФИО")]
        [StringLength(120, ErrorMessage = "ФИО должно быть не длиннее 120 символов.")]
        public string FullName { get; set; } = string.Empty;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!string.IsNullOrEmpty(Password) && (!Password.Any(char.IsLetter) || !Password.Any(char.IsDigit)))
                yield return new ValidationResult("В пароле должны быть буква и цифра.", [nameof(Password)]);

            if (!string.IsNullOrWhiteSpace(FullName))
            {
                var parts = FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length < 2 || parts.Any(part => !part.Any(char.IsLetter) ||
                    part.Any(c => !char.IsLetter(c) && c is not ('-' or '\'' or '’'))))
                    yield return new ValidationResult("Укажите фамилию и имя буквами. Можно использовать дефис или апостроф.", [nameof(FullName)]);
            }
        }

    }

    public class LoginViewModel
    {
        [Required(ErrorMessage = "Введите логин")]
        public string Login { get; set; } = string.Empty;

        [Required(ErrorMessage = "Введите пароль")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;
    }
}