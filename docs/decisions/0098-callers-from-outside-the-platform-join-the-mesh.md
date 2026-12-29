# 0098 — Callers from outside the platform join the mesh

**Status.** Accepted on 29 December 2026.

**Context.** Staging and production turn on Istio ambient with strict mutual TLS for the namespace `pricing`: a pod there refuses whatever does not come through the mesh. That setting was written but never installed anywhere ([#47](https://github.com/riadmaouchi/PricingDemo/issues/47), finding D8 of the review of 9 December). Reading it against the documentation of Istio showed that it could not have worked:

- The mesh carries every call to a pod through port 15008. No network policy opened it, so every call between services would have been dropped.
- The mesh gives the probes of the node a link-local address (169.254.7.127), which the policies did not let in either.
- Four callers live in other namespaces, outside the mesh, and would have been refused: the edge proxy, the PostgreSQL operator, Prometheus and KEDA.

**Decision.**

- **The callers join the mesh; the rule stays strict.** The four callers carry the label `istio.io/dataplane-mode: ambient` on their pods (`deploy/mesh`, and the `EnvoyProxy` of `cluster-baseline`). Relaxing the rule to `PERMISSIVE` would have let any pod speak in clear.
- **Only these pods join, not their namespaces.** What they receive, such as the calls of the Kubernetes API to their webhooks or of a browser to the edge, still arrives in clear, and stays accepted there.
- **The chart opens the mesh port only where there is a mesh** (`serviceMesh.enabled`, which the Helmfile sets from `meshMutualTls`).
- **CI installs it.** The `mesh` group installs the platform with the mesh on, checks that a pod of the mesh reaches the gateway while an identical one outside it is cut off, that Prometheus reads every target, and that a trader calibrates and trades. It runs every week and for a change of the files it depends on.

**Consequences.**

- Inside the mesh a network policy decides who may call a pod, no longer on which port: the real port travels inside the tunnel. A caller admitted on one port of a service can reach its others. Istio authorization policies would bring the port back; they need a service account per service, which the platform does not have yet.
- A new caller living in another namespace must be labelled, or it is cut off.
- The memory and latency the mesh costs are still not measured (#47), and the workstation keeps running without it.
