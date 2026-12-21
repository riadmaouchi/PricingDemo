export interface StoryReferencesVerdict {
  passed: boolean;
  written: string[];
  message: string;
}

export function storyReferencesVerdict(before: readonly string[], after: readonly string[], exitCode: number, output: string): StoryReferencesVerdict {
  const kept = new Set(before);
  const written = after.filter((reference) => reference.endsWith(".png") && !kept.has(reference)).sort((left, right) => left.localeCompare(right));
  if (written.length > 0) {
    return {
      passed: false,
      written,
      message: `${written.length} story references written (none existed for them): commit the files of story-references from the reports of the desk into web/stories-visual/references, then run again.`,
    };
  }
  if (exitCode !== 0) {
    return { passed: false, written, message: `stories differ from their references (expected, actual and diff in story-differences of the reports):\n${output}` };
  }
  return { passed: true, written, message: `${after.filter((reference) => reference.endsWith(".png")).length} story references matched` };
}
