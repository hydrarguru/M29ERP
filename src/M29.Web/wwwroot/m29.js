window.m29 = {
  systemIsDark: () => window.matchMedia('(prefers-color-scheme: dark)').matches,
  setTheme: theme => {
    if (theme) document.documentElement.dataset.theme = theme;
    else delete document.documentElement.dataset.theme;
  },
  download: async (name, stream) => {
    const url = URL.createObjectURL(new Blob([await stream.arrayBuffer()]));
    const link = Object.assign(document.createElement('a'), { href: url, download: name });
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 10000);
  },
  objectUrl: async stream => URL.createObjectURL(new Blob([await stream.arrayBuffer()])),
  revoke: url => URL.revokeObjectURL(url),
};
