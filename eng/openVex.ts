import { createHash } from "node:crypto";

export const openVexContext = "https://openvex.dev/ns/v0.2.0";
export const author = "Pricing platform CI";
export const notAffectedJustifications = [
  "component_not_present",
  "vulnerable_code_not_present",
  "vulnerable_code_not_in_execute_path",
  "vulnerable_code_cannot_be_controlled_by_adversary",
  "inline_mitigations_already_exist",
];

export interface TrivyReport {
  Results?: { Vulnerabilities?: TrivyVulnerability[] | null }[] | null;
}

interface TrivyVulnerability {
  VulnerabilityID: string;
  PkgName: string;
  InstalledVersion?: string;
  FixedVersion?: string;
  Severity?: string;
  PkgIdentifier?: { PURL?: string };
}

export interface Finding {
  vulnerability: string;
  package: string;
  packageName: string;
  fixedVersion: string;
  severity: string;
}

export interface Assessment {
  vulnerability: string;
  package: string;
  images: string[];
  status: string;
  justification?: string;
  impactStatement?: string;
  actionStatement?: string;
}

export interface Statement {
  vulnerability: { name: string };
  products: { "@id": string; subcomponents: { "@id": string }[] }[];
  status?: string;
  justification?: string;
  impact_statement?: string;
  action_statement?: string;
  timestamp?: string;
}

const quoted = (text: string, safe = "") => [...text].map((character) => (safe.includes(character) ? character : encodeURIComponent(character))).join("");

export function imagePurl(reference: string): string {
  const [repository = "", digest = ""] = reference.split("@");
  const slash = repository.lastIndexOf("/");
  const path = slash >= 0 ? repository.slice(0, slash) : "";
  const name = (slash >= 0 ? repository.slice(slash + 1) : repository).split(":")[0] ?? "";
  const repositoryUrl = path ? `${path}/${name}` : name;
  return `pkg:oci/${name}@${quoted(digest)}?repository_url=${quoted(repositoryUrl, "/")}`;
}

const byText = (left: string, right: string) => (left < right ? -1 : left > right ? 1 : 0);

export function findingsOf(report: TrivyReport): Finding[] {
  const findings = new Map<string, Finding>();
  for (const result of report.Results ?? []) {
    for (const vulnerability of result.Vulnerabilities ?? []) {
      const packageUrl = vulnerability.PkgIdentifier?.PURL || `pkg:generic/${vulnerability.PkgName}@${vulnerability.InstalledVersion ?? ""}`;
      findings.set(`${vulnerability.VulnerabilityID}\u0000${packageUrl}`, {
        vulnerability: vulnerability.VulnerabilityID,
        package: packageUrl,
        packageName: vulnerability.PkgName,
        fixedVersion: vulnerability.FixedVersion ?? "",
        severity: vulnerability.Severity ?? "UNKNOWN",
      });
    }
  }
  return [...findings.keys()].sort(byText).map((key) => findings.get(key) as Finding);
}

export function assessmentOf(assessments: readonly Assessment[], image: string, finding: Finding): Assessment | undefined {
  return assessments.find((assessment) => assessment.vulnerability === finding.vulnerability && assessment.package === finding.packageName && assessment.images.includes(image));
}

export function validated(assessments: Assessment[]): Assessment[] {
  for (const assessment of assessments) {
    if (assessment.status === "not_affected") {
      if (!notAffectedJustifications.includes(assessment.justification ?? "") || !assessment.impactStatement) {
        throw new Error(`${assessment.vulnerability}: not_affected needs a justification among ${notAffectedJustifications.join(", ")} and an impact statement`);
      }
    } else if (assessment.status === "affected") {
      if (!assessment.actionStatement) {
        throw new Error(`${assessment.vulnerability}: affected needs an action statement`);
      }
    } else {
      throw new Error(`${assessment.vulnerability}: an assessment is either not_affected or affected, not ${assessment.status}`);
    }
    if (!assessment.images || assessment.images.length === 0) {
      throw new Error(`${assessment.vulnerability}: an assessment names the images it covers`);
    }
  }
  return assessments;
}

export function statementOf(finding: Finding, product: string, assessment: Assessment | undefined): Statement {
  const entry: Statement = { vulnerability: { name: finding.vulnerability }, products: [{ "@id": product, subcomponents: [{ "@id": finding.package }] }] };
  if (assessment !== undefined) {
    entry.status = assessment.status;
    if (assessment.status === "not_affected") {
      entry.justification = assessment.justification ?? "";
      entry.impact_statement = assessment.impactStatement ?? "";
    } else {
      entry.action_statement = assessment.actionStatement ?? "";
    }
  } else if (finding.fixedVersion) {
    entry.status = "affected";
    entry.action_statement = `Update ${finding.packageName} to ${finding.fixedVersion}: the image is rebuilt on its next delivery.`;
  } else {
    entry.status = "under_investigation";
  }
  return entry;
}

function canonical(value: unknown): unknown {
  if (Array.isArray(value)) {
    return value.map(canonical);
  }
  if (value !== null && typeof value === "object") {
    return Object.fromEntries(Object.keys(value).sort(byText).map((key) => [key, canonical((value as Record<string, unknown>)[key])]));
  }
  return value;
}

export function documentOf(image: string, reference: string, report: TrivyReport, assessments: readonly Assessment[], timestamp: string) {
  const product = imagePurl(reference);
  const statements = findingsOf(report).map((finding) => ({ ...statementOf(finding, product, assessmentOf(assessments, image, finding)), timestamp }));
  const identity = createHash("sha256").update(JSON.stringify(canonical([product, statements]))).digest("hex");
  return { "@context": openVexContext, "@id": `https://openvex.dev/docs/pricing-platform/${identity}`, author, timestamp, version: 1, statements };
}

export function staleAssessments(assessments: readonly Assessment[], findingsByImage: ReadonlyMap<string, Finding[]>): string[] {
  return assessments.flatMap((assessment) =>
    assessment.images
      .filter((image) => {
        const findings = findingsByImage.get(image);
        return findings !== undefined && !findings.some((finding) => finding.vulnerability === assessment.vulnerability && finding.packageName === assessment.package);
      })
      .map((image) => `${assessment.vulnerability} in ${assessment.package} of ${image}`),
  );
}
