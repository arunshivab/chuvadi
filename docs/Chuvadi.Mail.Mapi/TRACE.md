# Chuvadi.Mail.Mapi: TRACE (test-only external data)

Every external file used while building or testing Chuvadi.Mail.Mapi, where it came from, its SHA-256, and what it was used for. **None of these files is in the repository or in the package, and no code was taken from any of them.** Specifications are listed in [SOURCES.md](SOURCES.md).

## 1. Apache POI test .msg files (Apache-2.0)

- **Source:** github.com/apache/poi, folder `test-data/hsmf`, commit `71f6ef22eee40fa27666165e43d410983cf6100e`, fetched on 30 Nov 2026 with a sparse clone (data only; POI's source was not read).
- **Licence:** Apache License 2.0. They are used as test data only and are not redistributed.
- **How they are used:** `tests/Chuvadi.Mail.Mapi.Tests/PoiCorpusTests.cs` runs when `CHUVADI_POI_TEST_DATA` names POI's `test-data` folder and reads `hsmf/<file>`. Each file is checked against the SHA-256 below before use. Without the variable those tests return at once.
- **What they established (30 Nov 2026):**
  - All 38 real-writer files open and read completely: every property, recipient, attachment, nested message and body.
  - The 3 files POI's own fuzzer made are refused cleanly.
  - B5: real writers store PidTagDisplayTo and PidTagDisplayCc (and sometimes the transport headers) with a NUL; 38 such values in 31 files.
  - B6: 152 zero-length string streams, read as "".
  - R1 (D-437): `blank.msg` and `simple_test_msg.msg` come from a writer that records each 8-bit string entry's size as the stream's own size and stores the NUL. All 35 such values end in NUL; all other 8,937 string and binary properties follow the spec.
- **Command used to fetch them:**
  ```
  git clone --depth 1 --filter=blob:none --sparse https://github.com/apache/poi.git poi
  git -C poi sparse-checkout set test-data/hsmf
  ```

| File | SHA-256 | Result |
|---|---|---|
| `51873.msg` | `21ccc86ef46abbacfbb9b49a7e5e510fa65befdf2116cd34cd4de8bdd57087a8` | opens; class `IPM.Note`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `53784_fails.msg` | `5b587479a3df9ee9026b600136d77d963224d834771d43b51aaa3149a96f5709` | opens; class `IPM.Note`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `53784_succeeds.msg` | `b464f0bbaa8cb9b40b4d0a52f4f9e326344702cad195550c7e189194ca6dd831` | opens; class `IPM.Note`, 0 attachments, 2 recipients, 2 strings flagged `TrailingNull` |
| `58214_extracted_attachment.msg` | `f442583a3aae625d2255063558ee9057c6d9b06419aa74d204dce5f20cb23926` | opens; class `IPM.Note`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `58214_with_attachment.msg` | `06a7b97925615e2296fa166db26da8b57d14f2eb3332da36dd6dd23a7a259517` | opens; class `IPM.Note`, 1 attachments, 1 recipients, 2 strings flagged `TrailingNull` |
| `ASCII_CP1251_LCID1049.msg` | `591eb7aab7d3a16dc64845fec7c211c245eaa6489ba6df39602df5ca93180649` | opens; class `IPM.Note`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `ASCII_UTF-8_CP1252_LCID1031.msg` | `ddbbbdfa745caf868120d3847a408beb08d441b8f4baf8b86b081e8dd1b7c27d` | opens; class `IPM.Note`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `ASCII_UTF-8_CP1252_LCID1031_HTML.msg` | `da9c8731ac16dde690493a8ca0d96323d36ea4300dc7d34614292f18d9b58eb8` | opens; class `IPM.Note`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `HTMLBodyBinary_CP1251.msg` | `fbab3d7d2ba92ad8cd917c3ce220f5efec19f5a21afab823ed1f9cf1d584792c` | opens; class `IPM.Note`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `HTMLBodyBinary_UTF-8.msg` | `6e6a9b5ad0045dae5477608bc67827741f074f61c80d6f005466ae931894d336` | opens; class `IPM.Note`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `attachment_msg_inlineImg.msg` | `b693cff4adde108a8067c8e3f16b1f7056963f415be09713ef26579434babd3e` | opens; class `IPM.Note`, 4 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `attachment_msg_pdf.msg` | `439a1fb117edd4c84b780fcf44bf1d5167166694130ced5743a70132a83c6970` | opens; class `IPM.Note`, 2 attachments, 1 recipients, 2 strings flagged `TrailingNull` |
| `attachment_test_msg.msg` | `4f5ab34d4e6bbb04945319dc0decdcfce785779bda618c89ca2eb0fe82e9caf0` | opens; class `IPM.Note`, 2 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `blank.msg` | `b9e5b5d8fac07e7be9604a3f9b039b9f824978d8b59cdeb2768d5182a03825c0` | opens (R1 writer form); class `IPM.Note\0`, 0 attachments, 0 recipients, 8 strings flagged `TrailingNull` |
| `bug66335.msg` | `1c62deaa6d13dbc521668a7c6c12a689c2fba3d8be290b194e76933938106a26` | opens; class `IPM.Note`, 0 attachments, 1 recipients, 2 strings flagged `TrailingNull` |
| `chinese-traditional.msg` | `b84c12748155dc57b41de02c6d43aa47e82b879020df070290633e9fd5ce7fdd` | opens; class `IPM.Note`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `clusterfuzz-testcase-minimized-POIHSMFFuzzer-4735011465854976.msg` | `56a323fbcf78dfc31b50735ed708721f85763e429df89db2f532157eca5040a0` | refused, `MapiFormatException`: The directory tree reaches entry 0 twice. (at '__nameid_version1.0') (POI's own fuzzer output) |
| `clusterfuzz-testcase-minimized-POIHSMFFuzzer-4848576776503296.msg` | `88678d46b49bd6022482cf915b17a4032469460b45063c7a3e26a5c93756e573` | refused, `MapiFormatException`: Property 0x00710102 has an entry but no __substg1.0_00710102 stream. (POI's own fuzzer output) |
| `clusterfuzz-testcase-minimized-POIHSMFFuzzer-5336473854148608.msg` | `134d86d865dabae10bd8ce2dbd8cdd8c02d261de69b47cece7102aa29ad735b7` | refused, `MapiFormatException`: A directory link points to entry 16646183 of 136. (at '') (POI's own fuzzer output) |
| `cyrillic_message.msg` | `8378273915639c4affdbe74a07105a653e3da752cd61882444deb5df771562c8` | opens; class `IPM.Note`, 0 attachments, 2 recipients, 2 strings flagged `TrailingNull` |
| `example_received_regular.msg` | `d6da9ebf3cd20ea23df5fbc2225681269e67f6808e93c68bf6a0162ccb642b4c` | opens; class `IPM.Note`, 1 attachments, 6 recipients, 2 strings flagged `TrailingNull` |
| `example_received_unicode.msg` | `d1aa06234247d23f1ebe0338488c02c20b98cb2e164c38c2aeef28820bfe95da` | opens; class `IPM.Note`, 1 attachments, 6 recipients, 2 strings flagged `TrailingNull` |
| `example_sent_regular.msg` | `2f3abc72e5a1da955b06256fb0e20078ad517b029d07edf4f4346941700e78af` | opens; class `IPM.Note`, 1 attachments, 8 recipients, 3 strings flagged `TrailingNull` |
| `example_sent_unicode.msg` | `04e1aad4a057823127641739614561769efcfc28487efe1e7e96148c6debb91a` | opens; class `IPM.Note`, 1 attachments, 8 recipients, 3 strings flagged `TrailingNull` |
| `keywords.msg` | `19c1ac9753cc1ee7eab1ebece51d97de64343567dec02cda7bedc30b8511a13a` | opens; class `IPM.Note`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `logsat.com_signatures_valid.msg` | `c32b01dcae2f347d10b94a560d16d055007c492ac92d174e080e5c97201fda65` | opens; class `IPM.Note.SMIME.MultipartSigned`, 1 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `lots-of-recipients.msg` | `c61024922279357818481b141e8f1155f8eb33344217a9a12428b4a48e63b319` | opens; class `IPM.Note`, 1 attachments, 1321 recipients, 2 strings flagged `TrailingNull` |
| `message_1979.msg` | `33b1251e344a411f69bed26b92bc44f720f38bb5b7fcb3ebeba44cb25f4d54b1` | opens; class `IPM.Note.EnterpriseVault.Shortcut`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `message_1980.msg` | `e964500f60c1e46f575acd12494cb469cdd4d256dccb64824bad733ec5272a74` | opens; class `IPM.Note.EnterpriseVault.Shortcut`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `message_1981.msg` | `5939211e998be8607bba13525ba84ae016d3fc57a658a39282fb63cd8c89aaa5` | opens; class `IPM.Note.EnterpriseVault.Shortcut`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `message_extra_hyphen_submission_chunk.msg` | `bd83053da11041b656b6627d36d5cb76d6cbff8ddfbc97f3eec9500010e921f8` | opens; class `IPM.Note`, 0 attachments, 2 recipients, 1 strings flagged `TrailingNull` |
| `message_normal_submission_chunk.msg` | `e1f7944b6163672b23d0bd39ff6a5f64ec5644aa8c2f838efdbdb884810d7bbe` | opens; class `IPM.Note`, 0 attachments, 2 recipients, 1 strings flagged `TrailingNull` |
| `msgClassAppointment.msg` | `e0a8fb568bc837c4f835a9e85e70280beb1b604b6223a3fa547b22c4860f3eb9` | opens; class `IPM.Appointment`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `msgClassContact.msg` | `ce4f7a28959ec6bbe95bdd3459ea7d805d1fec3ae8ab5673b79b6d29ff72dad0` | opens; class `IPM.Contact`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `msgClassPost.msg` | `2129a9a2b9d984319c7996bece611b7a9a59b5bc4a69e233685f6170d2737512` | opens; class `IPM.Post`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `msgClassStickyNote.msg` | `eda4bdadbb24f1b46fce385653c2519c79b944e5724180208541639dcd813525` | opens; class `IPM.StickyNote`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `msgClassTask.msg` | `3cd593624de75119a0b7d30ad40c62aa19e3b5444c59fece0155dd43a414e31c` | opens; class `IPM.Task`, 0 attachments, 0 recipients, 0 strings flagged `TrailingNull` |
| `no_recipient_address.msg` | `ba3c378c3612a1a72a030f3c198ddede9304ffe466f871585956cb87b553d0b3` | opens; class `IPM.Note`, 11 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `outlook_30_msg.msg` | `4ca32fdfeba6317ad0c818e4c12948bdbb385465e4665430b10751e13ea2adeb` | opens; class `IPM.Note`, 0 attachments, 18 recipients, 1 strings flagged `TrailingNull` |
| `quick.msg` | `5cf6dd0bd15c07b8b221f070f7d69590ee6803a6b64358b9deb93a147cf4611b` | opens; class `IPM.Note`, 0 attachments, 1 recipients, 1 strings flagged `TrailingNull` |
| `simple_test_msg.msg` | `2f33c79450c7b4fee53d2020ec142cbf762f94cbaf46600b0037bb071b502a22` | opens (R1 writer form); class `IPM.Note\0`, 0 attachments, 1 recipients, 32 strings flagged `TrailingNull` |

## 2. Arun's winmail.dat (private)

- **Source:** a real TNEF attachment from Arun's own mail, given to the Mail.Mapi chat on 30 Nov 2026. It is private: not committed, not used by any test, not shared further.
- **SHA-256:** `b6099b73d51334711699d2293d8778766a0a7e5214019eaefbfcfeb685b03a0b`. 12,319 bytes.
- **What it established:** B11. The old-style attDateSent and attDateModified (DTR, no time zone) equal PidTagClientSubmitTime and PidTagLastModificationTime (UTC) in the same file to the second, so the writer stored UTC and reading those dates as UTC gives the right instant. Every attribute checksum is valid.
