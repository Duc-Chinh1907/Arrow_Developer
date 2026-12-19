// Where a Java file sits: its project root and its package. Pure code (the file system is passed in), unit tested.
import * as path from "path";

/** Build files that mark a Maven or Gradle project (P01 §4.1). */
export const BUILD_FILES = ["pom.xml", "build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts"];

/**
 * The project to pass as `--project`: the topmost folder between `file` and `stop` (the workspace folder) that has a build file,
 * so that a module of a multi-module build gives its root. Without any build file: `stop`.
 */
export function projectRootOf(file: string, stop: string, exists: (p: string) => boolean): string {
  const limit = path.resolve(stop);
  let dir = path.dirname(path.resolve(file));
  let found: string | undefined;
  for (;;) {
    if (BUILD_FILES.some((b) => exists(path.join(dir, b)))) {
      found = dir;
    }
    if (samePath(dir, limit)) {
      break;
    }
    const parent = path.dirname(dir);
    if (parent === dir || !isInside(parent, limit)) {
      break;
    }
    dir = parent;
  }
  return found ?? limit;
}

/** The package of a folder under a `src/main/java` source root, e.g. `com.acme`; null when it is not under one. */
export function packageOfFolder(folder: string): string | null {
  const parts = path.resolve(folder).split(/[\\/]+/);
  for (let i = parts.length - 3; i >= 0; i--) {
    if (parts[i] === "src" && parts[i + 1] === "main" && parts[i + 2] === "java") {
      const rest = parts.slice(i + 3).filter((p) => p.length > 0);
      return rest.length > 0 && rest.every((p) => /^[A-Za-z_$][\w$]*$/.test(p)) ? rest.join(".") : null;
    }
  }
  return null;
}

/** True for a `.java` file of production code (under `src/main/java`). */
export function isMainJava(file: string): boolean {
  return /\.java$/i.test(file) && /[\\/]src[\\/]main[\\/]java[\\/]/.test(path.resolve(file));
}

/** Concrete top-level types a test can be generated for: line index and name. Interfaces and abstract classes are left out. */
export function testableClasses(source: string): { line: number; name: string }[] {
  const result: { line: number; name: string }[] = [];
  const lines = source.split(/\r?\n/);
  let depth = 0;
  let inBlockComment = false;
  for (let i = 0; i < lines.length; i++) {
    const raw = lines[i] ?? "";
    let code = "";
    // Strip comments and strings well enough to count braces.
    for (let j = 0; j < raw.length; j++) {
      if (inBlockComment) {
        if (raw.startsWith("*/", j)) {
          inBlockComment = false;
          j++;
        }
        continue;
      }
      if (raw.startsWith("/*", j)) {
        inBlockComment = true;
        j++;
        continue;
      }
      if (raw.startsWith("//", j)) {
        break;
      }
      const c = raw[j];
      if (c === '"' || c === "'") {
        const end = raw.indexOf(c, j + 1);
        j = end < 0 ? raw.length : end;
        continue;
      }
      code += c;
    }
    if (depth === 0) {
      const match = /^\s*((?:public|final|strictfp|sealed|non-sealed|abstract|static)\s+)*(class|enum|record)\s+([A-Za-z_$][\w$]*)/.exec(code);
      if (match && !/\babstract\b/.test(match[1] ?? "")) {
        result.push({ line: i, name: match[3] as string });
      }
    }
    for (const c of code) {
      if (c === "{") {
        depth++;
      } else if (c === "}") {
        depth = Math.max(0, depth - 1);
      }
    }
  }
  return result;
}

function samePath(a: string, b: string): boolean {
  return process.platform === "win32" ? a.toLowerCase() === b.toLowerCase() : a === b;
}

function isInside(child: string, parent: string): boolean {
  const relative = path.relative(parent, child);
  return relative === "" || (!relative.startsWith("..") && !path.isAbsolute(relative));
}
