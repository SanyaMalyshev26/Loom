using System.ComponentModel.DataAnnotations;

namespace Loom.Models;

public class LoginViewModel
{
    [Required(ErrorMessage = "Введите логин")]
    [StringLength(256, MinimumLength = 3, ErrorMessage = "Логин должен содержать от 3 до 256 символов")]
    public string UserName { get; set; } = "";

    [Required(ErrorMessage = "Введите пароль")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }
}
