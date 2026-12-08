import { dotnet } from "./_framework/dotnet.js";

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

globalThis.m29GetTheme = () => {
  try {
    return localStorage.getItem("m29.theme");
  } catch {
    return null;
  }
};
globalThis.m29SetTheme = (value) => {
  try {
    localStorage.setItem("m29.theme", value);
  } catch {}
};

globalThis.m29GetSession = () => {
  try {
    return sessionStorage.getItem("m29.session");
  } catch {
    return null;
  }
};
globalThis.m29SetSession = (value) => {
  try {
    sessionStorage.setItem("m29.session", value);
  } catch {}
};
globalThis.m29ClearSession = () => {
  try {
    sessionStorage.removeItem("m29.session");
  } catch {}
};

window.addEventListener("beforeunload", (event) => {
  if (globalThis.m29HasUnsavedChanges) event.preventDefault();
});

const loginForm = document.getElementById("login");
const loginUsername = document.getElementById("login-username");
const loginPassword = document.getElementById("login-password");
const loginButton = loginForm.querySelector("button");
const loginError = document.getElementById("login-error");

globalThis.m29ShowLogin = () => {
  document.documentElement.dataset.theme = globalThis.m29GetTheme() ?? "System";
  loginForm.hidden = false;
  (loginUsername.value ? loginPassword : loginUsername).focus();
};
globalThis.m29HideLogin = () => {
  loginForm.hidden = true;
  loginPassword.value = "";
};
globalThis.m29SetLoginStatus = (error, connection, version) => {
  loginError.textContent = error;
  loginError.hidden = !error;
  document.getElementById("login-connection").textContent = connection;
  document.getElementById("login-version").textContent = version;
};

const dotnetRuntime = await dotnet
  .withDiagnosticTracing(false)
  .withApplicationArgumentsFromQuery()
  .create();

const config = dotnetRuntime.getConfig();
const exports = await dotnetRuntime.getAssemblyExports(config.mainAssemblyName);

// A real form lets the browser and password managers fill and save the login; the Avalonia canvas has no fields they can see.
loginForm.addEventListener("submit", async (event) => {
  event.preventDefault();
  const [id, password] = [loginUsername.value, loginPassword.value];
  loginButton.disabled = true;
  try {
    const ok = await exports.M29.Client.Browser.BrowserLogin.LoginAsync(id, password);
    if (ok && globalThis.PasswordCredential) {
      await navigator.credentials.store(new PasswordCredential({ id, password })).catch(() => {});
    }
  } finally {
    loginButton.disabled = false;
  }
});

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
