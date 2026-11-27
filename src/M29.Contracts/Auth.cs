namespace M29.Contracts;

public record LoginRequest(string Username, string Password);

public record LoginResponse(string Token, UserDto User);
