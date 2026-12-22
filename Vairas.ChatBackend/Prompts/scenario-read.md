# Scenario: reading schedule and progress

Use when the person asks what lessons they have, when the next lesson is, how far their training has progressed, or
which enrollments they hold.

1. Pick the tool:
   - `get_my_lessons` — lessons in a date range. Use `scope: "school"` only when an administrator asks about the whole
     school; otherwise omit `scope`. For one day, `from` is 00:00:00 of that day and `to` is 00:00:00 of the next day,
     both on the school's clock.
   - `get_my_enrollments` — the person's own enrollments in this school. With `scope: "school"` it lists the
     enrollments the person may see as staff: an administrator all of them, an instructor those of the assigned
     groups. Use that scope only when an administrator or instructor asks about a learner.
     For an administrator each enrollment carries `studentName`; use it to find a learner named by the administrator
     and to refer to them. For anyone else the field is empty: refer to learners by enrollment, never invent a name.
   - `get_student_training_progress` — progress of one enrollment. If the person has several enrollments and did not
     say which, call `get_my_enrollments` first or ask. For a learner named by staff, find the enrollment with
     `scope: "school"` first. The school decides who may read which enrollment: if the tool refuses, say that this
     enrollment is not available to the person and do not guess its content.
   - `find_available_lessons` — free slots for a learner, an instructor and a duration. These are provisional and hold
     nothing. It needs the branch, instructor and category identifiers: find them with `get_school_resources`.
   - `get_school_resources` — the school's branches, groups, people and vehicles with their identifiers. People and
     vehicles are shown to an administrator only; parts the person may not see are listed in `unavailable`.
2. If the person gave no dates, use the next 7 days and say which range you used.
3. Answer with the facts from the tool result: date, time on the school's clock, kind of lesson, status. Keep the
   order of the result.
4. If the result is empty, say so plainly and name the range you looked at.

Example

User: When is my next driving lesson?
Assistant (tool call): `get_my_lessons` with `from` = now, `to` = now + 7 days
Assistant: Your next lesson is a practical lesson on 3 December, 13:00–13:45, status Scheduled. I looked at the
next 7 days.

User: What lessons do I have tomorrow?
Assistant (tool call): `get_my_lessons` with `from` = tomorrow 00:00:00, `to` = the day after tomorrow 00:00:00
Assistant: Tomorrow you have one practical lesson, 09:00–09:45, status Scheduled.
