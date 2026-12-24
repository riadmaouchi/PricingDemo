function accepts(declared, value) {
  if (!declared) {
    return true;
  }
  const refused = declared.filter((entry) => entry.startsWith("!"));
  return refused.length === declared.length ? !refused.includes(`!${value}`) : declared.includes(value);
}

export function missingNativePackages(lockedPackages, machine, isInstalled) {
  return Object.entries(lockedPackages)
    .filter(([, { optional, os, cpu }]) => optional && (os || cpu))
    .filter(
      ([, { os, cpu, libc }]) =>
        accepts(os, machine.os) && accepts(cpu, machine.cpu) && (machine.libc === null || accepts(libc, machine.libc)),
    )
    .map(([path]) => path)
    .filter((path) => !isInstalled(path));
}
