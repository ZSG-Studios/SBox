# Reading job agendas

Mount [Harbor and HarborAgenda](Addons/JobAgendas.md), approve the clerk job and run `rp_jobs_refresh`. Install the [reviewed wording](Configuration/JobAgendaApprovals.md) and run `rp_agendas_reload` on the dedicated host. The first successful discovery also attempts to load approvals if no reload has occurred.

A ready clerk can enter `rp_agenda` to receive a private copy of the instructions. The command takes no job ID. It uses the current approved job and rechecks mounted text on every request. A missing or duplicate job reference invalidates discovery. Removing just the companion pack leaves job membership unchanged. Editing the text hides the entry until it matches an approval.

An invalid approval reload keeps the last valid decisions. Use `{}` to revoke all approvals. The pack itself contains public text. This command neither runs the instructions nor grants permissions, items or money.
