export const withoutCommentLines = (code: string) =>
  code
    .split("\n")
    .filter((line) => !line.trimStart().startsWith("//"))
    .join("\n");
