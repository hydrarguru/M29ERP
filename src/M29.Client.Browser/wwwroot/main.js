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

const dotnetRuntime = await dotnet
  .withDiagnosticTracing(false)
  .withApplicationArgumentsFromQuery()
  .create();

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
