window.m29 = {
  systemIsDark: () => window.matchMedia('(prefers-color-scheme: dark)').matches,
  setTheme: theme => {
    if (theme) document.documentElement.dataset.theme = theme;
    else delete document.documentElement.dataset.theme;
  },
};
