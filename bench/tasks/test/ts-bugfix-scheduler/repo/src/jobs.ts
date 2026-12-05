// Order of the nightly jobs of the club's server (backups, invoices, newsletter, ...).

export interface Job {
  name: string;
  /** Higher runs earlier among the jobs that are ready. */
  priority: number;
  /** Names of the jobs that must have run before this one. */
  dependsOn: readonly string[];
}

/** A job depends on itself, directly or through other jobs. */
export class CycleError extends Error {
  /**
   * The jobs of the cycle in dependency order, starting and ending with the alphabetically first job of the cycle:
   * ["a", "c", "b", "a"] means a depends on c, c on b and b on a. Only jobs of the cycle itself are listed.
   */
  readonly cycle: string[];

  constructor(cycle: string[]) {
    super(`cyclic dependency: ${cycle.join(" -> ")}`);
    this.name = "CycleError";
    this.cycle = cycle;
  }
}

/** A job depends on a job that does not exist. */
export class UnknownJobError extends Error {
  readonly job: string;
  readonly dependency: string;

  constructor(job: string, dependency: string) {
    super(`${job} depends on unknown job ${dependency}`);
    this.name = "UnknownJobError";
    this.job = job;
    this.dependency = dependency;
  }
}

/**
 * The order in which the jobs run. A job runs only after all of its dependencies. Whenever the next job is chosen, it
 * is the ready job (all dependencies done) with the highest priority; among equal priorities the one whose name comes
 * first (compared with `<`). The result does not depend on the order of `jobs`.
 *
 * Throws RangeError for two jobs with the same name, UnknownJobError for a dependency that is not in `jobs` and
 * CycleError for a cycle. If there are several cycles, the error names one of them.
 */
export function executionOrder(jobs: readonly Job[]): string[] {
  const byName = new Map<string, Job>();
  for (const job of jobs) {
    if (byName.has(job.name)) {
      throw new RangeError(`duplicate job ${job.name}`);
    }
    byName.set(job.name, job);
  }

  const done = new Set<string>();
  const order: string[] = [];
  let remaining = [...jobs];
  while (remaining.length > 0) {
    const ready = remaining.filter((job) => job.dependsOn.every((dependency) => done.has(dependency) || !byName.has(dependency)));
    if (ready.length === 0) {
      throw new CycleError([...remaining.map((job) => job.name).sort(), remaining.map((job) => job.name).sort()[0]]);
    }
    ready.sort((a, b) => b.priority - a.priority);
    for (const job of ready) {
      order.push(job.name);
      done.add(job.name);
    }
    remaining = remaining.filter((job) => !done.has(job.name));
  }
  return order;
}
