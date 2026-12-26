-- The role of a message is text holding the C# name of the value. The other four vocabularies are already limited by
-- constraints and by ai_guard; the role was limited only by its enum type, which no longer exists.
ALTER TABLE chat_message ADD CONSTRAINT message_role_known CHECK (role IN ('User','Assistant'));
